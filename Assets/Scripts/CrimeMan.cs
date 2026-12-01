using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Somebody who has a part in a crime: a robber, the officer who deals with him, a victim. The body is an ordinary Ped led by a Mind in its
// Scene job (it walks, bleeds, falls over and gets up like everybody else); this decides what it does next.
[DefaultExecutionOrder(42)]
public class CrimeMan : MonoBehaviour
{
    public static readonly List<CrimeMan> all = new List<CrimeMan>();
    public enum Side { Crook, Cop, Folk }
    public enum Act { Stand, Go, Aim, Fight, Hands, Kneel, Cuffed, Cower, Flee, Phone, Work, Ride, Chase }
    public Ped p; public HumanBody body; public Person who; public Side side; public CrimeScene scene; public CrimeCar unit; public Act act; public Gun gun = Gun.Fists; public float nerve = .5f, hp0 = 100, t, shotAt = -99, seenCop = -99; public int cash; [System.NonSerialized] public float cuffT, workT, leadT; public bool boss, masked, gaveUp, arrested, away, deadSeen, wantsOut, cuffed; public Car ride; public CrimeMan led, guard;
    public Vector3 goal; public float speed = 1.5f, near = .9f; public Transform look; public Vector3? lookAt; public System.Action then;
    CrimeArms arms; GameObject bag, mask; float seen, losT, retargetT, strafeT, strafeS = 1, coverT, coverCd, stuckT, probeT, loopT, barkT, hideT, stamina = 1, punchT, panicT; bool los, there; Vector3 probe; Vector3? cover, run; static Game G => Game.I;
    public Ped foe; public bool foePlayer;
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

    public Vector3 Pos => transform.position; public bool Alive => this && p && !p.Dead; public bool Down => !p || p.Down; public bool Able => Alive && !p.Down && !arrested && !gaveUp; public bool There => there; public bool Stuck => stuckT > 4; public bool Riding => p && p.st == Ped.State.Ride; public bool Busy => body && Boarding.Active(body); public Vector3 Chest => p.Down ? p.Center : p.Chest; public string Name => who != null ? who.name : side == Side.Cop ? "Officer" : "Somebody"; public bool Armed => p && p.gun != Gun.Fists && p.armed;

    // ------------------------------------------------------------------ where they come from
    // a new person with a name; crooks wear dark things
    public static CrimeMan Make(CrimeScene s, Side side, Vector3 pos, float yaw, Gun g = Gun.Fists, bool female = false, Ped.Unit unit = Ped.Unit.Patrol)
    {
        if (World.walks.Count == 0) return null; if (Physics.Raycast(pos + Vector3.up * 1.6f, Vector3.down, out var h, 6, Game.GroundMask, QueryTriggerInteraction.Ignore)) pos.y = h.point.y; Ped pd; Person q = null;
        if (side == Side.Cop) { pd = Ped.SpawnCop(pos, unit); pd.transform.rotation = Quaternion.Euler(0, yaw, 0); }
        else { q = Npcs.Roll(female); if (side == Side.Crook) { Dress(q); q.nature = Random.value < .5f ? Nature.Hot : Nature.Grumpy; } pd = Ped.SpawnPerson(q, pos, yaw); }
        var m = Take(s, side, pd); m.who = q; m.hp0 = pd.hp = side == Side.Crook ? 95 : side == Side.Cop ? 110 : 80; if (side == Side.Cop) { m.gun = Gun.Pistol; pd.gun = Gun.Pistol; pd.armed.Equip(Gun.Pistol); } else if (g != Gun.Fists) m.Draw(g); m.nerve = side == Side.Cop ? .9f : Random.Range(.15f, .9f); return m;
    }
    // their clothes: a handful of dark looks per model, painted once and shared
    static readonly Dictionary<int, List<(Outfit o, Material m)>> wardrobe = new Dictionary<int, List<(Outfit, Material)>>();
    static void Dress(Person q)
    {
        int v = (q.female ? 2 : 0) + Random.Range(0, 2); if (PeopleLook.Female(v) != q.female) return; if (!wardrobe.TryGetValue(v, out var l)) wardrobe[v] = l = new List<(Outfit, Material)>(); l.RemoveAll(x => !x.m); if (l.Count < 3) { var o = Dark(q.look); o.pooled = o.cop = false; o.unit = 0; o.style = v; l.Add((o, PeopleLook.MakeMaterial(v, PeopleLook.Compose(v, o, Gfx.Q >= 1 ? 1024 : 512)))); } var u = l[Random.Range(0, l.Count)]; q.style = v; q.look = u.o; q.mat = u.m;
    }
    static Outfit Dark(Outfit o) { Color[] tops = { Outfit.Hex("1b1b1e"), Outfit.Hex("23262b"), Outfit.Hex("2a2f3a"), Outfit.Hex("3a1518"), Outfit.Hex("2c3327"), Outfit.Hex("15171c") }; o.shirt = tops[Random.Range(0, tops.Length)]; o.pants = Random.value < .6f ? Outfit.Hex("17181c") : Outfit.Hex("2b3a55"); return o; }
    // somebody who is there already
    public static CrimeMan Take(CrimeScene s, Side side, Ped pd)
    {
        var m = pd.GetComponent<CrimeMan>(); if (!m) m = pd.gameObject.AddComponent<CrimeMan>(); m.p = pd; m.body = pd.body; m.who = pd.who; m.side = side; m.scene = s; if (!all.Contains(m)) all.Add(m); pd.Lead().Set(Job.Scene); if (s != null) (side == Side.Crook ? s.gang : side == Side.Folk ? s.folk : s.cops).Add(m); m.probe = m.Pos; return m;
    }
    public static CrimeMan Of(Ped q) => q ? q.GetComponent<CrimeMan>() : null;
    void OnDestroy() { all.Remove(this); if (bag) Destroy(bag); if (mask) Destroy(mask); }
    // done here: an ordinary passer-by again
    public void Release(bool panic = false)
    {
        if (!this) return; Put(BodyPose.P.None); if (arms) Destroy(arms); var q = p; if (q && !q.Dead) { if (q.st == Ped.State.Ride) q.Unseat(true); q.Holster(); q.gun = Gun.Fists; q.temp = side != Side.Folk || q.who == null; if (q.cop) { q.mind = null; q.st = Ped.State.Cop; q.StandDown(); } else { q.Lead(); Npcs.Release(q); if (panic) q.Panic(Pos - transform.forward * 4); } } Destroy(this);
    }

    // ------------------------------------------------------------------ orders
    public void Go(Vector3 to, float sp, float nearBy = .9f, System.Action done = null) { if (act != Act.Go || (goal - to).sqrMagnitude > .25f) { there = false; stuckT = 0; } Set(Act.Go); goal = to; speed = sp; near = nearBy; then = done; }
    public void Set(Act a) { if (act == a) return; if (act == Act.Hands || act == Act.Kneel || act == Act.Phone) Put(BodyPose.P.None); if (act == Act.Cower) body.Play("Idle", .25f); act = a; t = 0; then = null; run = null; cover = null; body.crouch = false; if (a != Act.Aim && a != Act.Fight && a != Act.Go && a != Act.Chase && p.armed) p.armed.aiming = false; if (a == Act.Hands) Put(BodyPose.P.Hands); if (a == Act.Kneel) Put(BodyPose.P.Kneel); }
    public void Stand(Vector3? at = null) { Set(Act.Stand); lookAt = at; }
    public void Aim(Transform at) { Set(Act.Aim); look = at; }
    public void Aim(Vector3 at) { Set(Act.Aim); look = null; lookAt = at; }
    void Out() { if (!p.armed || p.gun == Gun.Fists) return; if (p.armed.Held == Gun.Fists) p.armed.Equip(p.gun); p.armed.Show(true); }
    public void Fight(Ped q) { Out(); foe = q; foePlayer = false; if (act != Act.Fight) { Set(Act.Fight); seen = 0; } }
    public void FightPlayer() { Out(); foe = null; foePlayer = true; p.foe = true; if (act != Act.Fight) { Set(Act.Fight); seen = 0; } }
    public void Put(BodyPose.P pose, float sec = 0) { if (body) BodyPose.On(body).Set(pose, sec); }
    public void Draw(Gun g) { if (g == Gun.Fists) { p.Holster(); p.gun = Gun.Fists; return; } gun = g; p.Arm(g); }
    public void Say(string[] lines, float chance = 1) { if (Alive && Random.value < chance && Time.time > barkT) { barkT = Time.time + 2.2f; Npcs.Bark(p, lines[Random.Range(0, lines.Length)], side == Side.Cop ? new Color(.7f, .85f, 1) : side == Side.Crook ? new Color(1, .75f, .6f) : Color.white); } }
    // nothing more to lose: hands up, gun on the ground
    public void GiveUp() { if (gaveUp || !Alive) return; gaveUp = true; p.foe = false; if (Armed) { G.DropWeapon(p.gun, Pos + transform.forward * .7f); p.Holster(); p.gun = Gun.Fists; } DropBag(); Say(CrimeLines.GIVEUP); Set(Act.Hands); Bus.Emit("npc.crime", "surrender"); }
    public CrimeArms Arms => arms ? arms : arms = CrimeArms.On(body);
    public void Cuff() { cuffed = gaveUp = true; Put(BodyPose.P.None); Arms.Set(CrimeArms.P.Cuffed); Set(Act.Cuffed); Sfx.At(Sfx.Reload, Pos + Vector3.up, .5f, 1.6f, 20); }

    // ------------------------------------------------------------------ the bag, the mask
    public void Carry(int money) { cash += money; if (bag) return; bag = LootBag.Model(); bag.transform.SetParent(body.Bone("chest") ? body.Bone("chest") : transform, false); bag.transform.position = (body.Bone("chest") ? body.Bone("chest").position : Pos + Vector3.up * 1.2f) - transform.forward * .24f - Vector3.up * .22f; bag.transform.rotation = transform.rotation * Quaternion.Euler(0, 0, 8); }
    public void DropBag() { if (cash <= 0) { if (bag) Destroy(bag); return; } var info = new RobInfo { place = scene != null ? scene.where : "the street", kind = "recovered", pos = Pos }; LootBag.Throw(Pos + Vector3.up * .9f - transform.forward * .4f, Vector3.up * 1.5f - transform.forward, cash, info); cash = 0; if (bag) Destroy(bag); }
    public void Mask(int kind) { if (mask || !body) return; masked = true; mask = CrimeLook.Mask(body, kind); }

    // ------------------------------------------------------------------ every frame
    Collider col; bool off;
    void Update()
    {
        if (!p || !G) return; float dt = Time.deltaTime; t += dt; if (!col) col = GetComponent<CapsuleCollider>(); bool busy = Busy && !Riding; if (col && busy && !off && col.enabled) { off = true; col.enabled = false; } else if (col && off && !busy) { off = false; col.enabled = true; }
        if (p.Dead) { if (!deadSeen) { deadSeen = true; DropBag(); if (arms) Destroy(arms); scene?.OnDead(this); } return; }
        if (p.st == Ped.State.Knocked || p.st == Ped.State.GetUp) { if (act == Act.Cuffed) { } stuckT = 0; return; }
        if (Riding) { RideTick(dt); return; } if (p.mind == null) p.Lead(); if (p.mind == null) return; if (p.st != Ped.State.Lead) p.st = Ped.State.Lead; if (p.mind.job != Job.Scene) p.mind.Set(Job.Scene); if (p.Boards) { p.Wait(); return; } if (p.stagger > 0) return;
        Vector3? gaze = look ? look.position + Vector3.up * 1.4f : lookAt; p.mind.gaze = (act == Act.Stand || act == Act.Aim || act == Act.Work || act == Act.Hands) && gaze.HasValue ? gaze : Pos + transform.forward * 9 + Vector3.up * 1.5f; p.mind.asleep = false; if (hideT > 0) hideT -= dt;
        switch (act)
        {
            case Act.Stand: p.Halt(); if (gaze.HasValue) p.Turn(gaze.Value, dt * 1.4f); break;
            case Act.Work: p.Halt(); if (gaze.HasValue) p.Turn(gaze.Value, dt * 2); break;
            case Act.Go: if (Walk(goal, speed, near, dt)) { there = true; p.Halt(); if (gaze.HasValue) p.Turn(gaze.Value, dt); if (then != null) { var f = then; then = null; f(); } } else { there = false; Watch(dt); } break;
            case Act.Aim: { p.Halt(); if (gaze.HasValue) { p.Turn(gaze.Value, dt * 2.2f); if (Armed) { p.armed.aiming = true; p.armed.aimPoint = gaze.Value - Vector3.up * .2f; } } break; }
            case Act.Hands: p.Halt(); if (gaze.HasValue) p.Turn(gaze.Value, dt); break;
            case Act.Kneel: case Act.Cuffed: p.Halt(); break;
            case Act.Cower: p.pace = 0; body.Play("Cower", .25f); break;
            case Act.Phone: Phone(dt); break;
            case Act.Fight: if (Armed) GunFight(dt); else FistFight(dt); break;
            case Act.Flee: Flee(dt); break;
            case Act.Chase: if (foe) Chase(dt); else Stand(); break;
        }
    }
    // through doors: a room is left and entered where its door is
    static Vector3 Via(Vector3 pos, Vector3 to, out bool last)
    {
        last = false; var ra = Room.At(pos); var rb = Room.At(to); if (ra == rb) { last = true; return to; } var r = ra ?? rb; var d = r.P("door"); d.y = pos.y; Vector3 inn = d - r.Out * .9f, outt = d + r.Out * 1.6f; if (ra != null) return Flat(pos - inn).magnitude > .75f && Vector3.Dot(pos - d, r.Out) < -.5f ? inn : outt; return Vector3.Dot(pos - d, r.Out) > .4f && Flat(pos - outt).magnitude > .8f ? outt : inn;
    }
    bool Walk(Vector3 to, float sp, float nearBy, float dt)
    {
        var pos = Pos; float d = Flat(to - pos).magnitude; if (d <= nearBy && Mathf.Abs(to.y - pos.y) < 2.5f && Room.At(pos) == Room.At(to)) return true; if (there && d < nearBy + .35f) return true;
        probeT += dt; if (probeT > 1) { float moved = Flat(pos - probe).magnitude; probe = pos; probeT = 0; stuckT = moved < Mathf.Min(.3f, sp * .25f) ? stuckT + 1 : Mathf.Max(0, stuckT - 1.5f); if (stuckT == 2 || stuckT == 5) p.FlipSide(); }
        var at = Via(pos, to, out bool last); if (Room.At(pos) != null || !last && Flat(at - pos).magnitude < 14 && Ped.Open(pos, at)) { var v = Flat(at - pos); p.Stride(v, last && d < 2 ? Mathf.Max(1.1f, sp * d / 2) : sp, dt, at); return false; }
        if (sp > 3.1f) Run(at, sp, dt); else p.mind.MoveTo(at, sp, dt, last ? nearBy : .6f); return false;
    }
    // running: straight when nothing is in the way, else along the sidewalks, and nobody waits for the cars
    List<Vector3> way; int wi; Vector3 wayTo; float wayT, openT; bool open;
    void Run(Vector3 to, float sp, float dt)
    {
        var pos = Pos; float d = Flat(to - pos).magnitude; openT -= dt; bool fresh = openT <= 0; if (fresh) { openT = .25f; open = d < 50 && Ped.Open(pos, to); } var at = to;
        if (!open)
        {
            if (way == null || Flat(wayTo - to).magnitude > 7 || Time.time > wayT) { way = World.FootRoute(pos, to); wi = 0; wayTo = to; wayT = Time.time + 6; }
            if (way.Count > 0) { while (wi < way.Count - 1 && (Flat(way[wi] - pos).magnitude < 1.5f || Flat(way[wi] - pos).magnitude < 5 && Vector3.Dot(Flat(way[wi + 1] - way[wi]), Flat(pos - way[wi])) > 0)) wi++; if (fresh && wi < way.Count - 1 && Flat(way[wi + 1] - pos).magnitude < 26 && Ped.Open(pos, way[wi + 1])) wi++; at = way[wi]; }
            // stuck where nobody looks: round the next corner
            if (stuckT > 5 && wi < way.Count - 1 && !Crime.Seen(pos) && !Crime.Seen(way[wi + 1]) && Aliens.Ground(way[wi + 1], pos.y, out var g)) { p.transform.position = g; p.Freeze(); stuckT = 0; wi++; }
        }
        p.Stride(Flat(at - pos), sp, dt, at);
    }
    // on the way somewhere with a gun in the hand: pointed at whoever it is meant for
    void Watch(float dt) { if (!Armed || !look) return; p.armed.aimPoint = look.position + Vector3.up * 1.2f; p.armed.aiming = (look.position - Pos).sqrMagnitude < 144; }
    void RideTick(float dt) { var c = p.rideCar; if (!c || !c.gameObject.activeInHierarchy) { p.Unseat(true); return; } if (p.mind != null) p.mind = null; if (c.dead) { p.Unseat(true); p.Lead(); p.Blast(Random.Range(60f, 170f), c.transform.position, Vector3.up * 5 + Random.insideUnitSphere * 3, false); return; } if (c.Sinking) { p.Unseat(true); p.Lead(); return; } if (c.playerDriven && side == Side.Crook) { p.Unseat(true); p.Lead(); GiveUp(); } }
    public void Sit(Car c, int seat) { if (!c || Riding || Down) return; Set(Act.Ride); if (arms && !cuffed) arms.Set(CrimeArms.P.None); p.Sit(c, seat); ride = c; p.mind = null; }
    public void Rise(bool now = false) { if (!Riding) return; p.Unseat(now); p.Lead().Set(Job.Scene); ride = null; Set(Act.Stand); }

    // ------------------------------------------------------------------ fighting
    public void Target(out Vector3 feet, out Vector3 chest, out float ts)
    {
        if (foePlayer || !foe) { var pl = G.player; feet = G.PlayerPos; chest = feet + Vector3.up * (pl.InCar ? .8f : pl.IsDown ? .35f : pl.crouching ? .8f : 1.15f); ts = pl.InCar ? pl.car.rb.linearVelocity.magnitude : pl.Speed; return; }
        feet = foe.transform.position; chest = foe.Down ? foe.Center : foe.Chest; ts = foe.pace;
    }
    bool Sees(Vector3 chest) => !Physics.Linecast(Pos + Vector3.up * 1.5f, chest, out var h, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore) || foe && foe.rideCar && h.collider.GetComponentInParent<Car>() == foe.rideCar || foePlayer && G.player.InCar && h.collider.GetComponentInParent<Car>() == G.player.car;
    // is somebody in the way who has nothing to do with it?
    bool Clear(Vector3 m, Vector3 to)
    {
        float L = to.magnitude; if (L < .6f) return false; var d = to / L; bool In(Vector3 c) { var r = c - m; float k = Vector3.Dot(r, d); return k > .5f && k < L + 4 && (r - d * k).magnitude < .55f + k * .012f; } if (!foePlayer && !G.busy && In(G.PlayerPos + Vector3.up * (G.player.InCar ? .8f : 1.1f))) return false; foreach (var q in Ped.all) { if (!q || q == p || q == foe || q.Dead || (q.transform.position - Pos).sqrMagnitude > 60 * 60) continue; var x = Of(q); if (x && x.side != side && x.side != Side.Folk && !x.gaveUp) continue; if (In(q.transform.position + Vector3.up)) return false; } return true;
    }
    void GunFight(float dt)
    {
        if (foePlayer ? G.busy : !foe || foe.Dead) { p.Halt(); if (p.armed) p.armed.aiming = false; return; } Target(out var tp, out var chest, out float ts); var pos = Pos; var v = Flat(tp - pos); float d = v.magnitude; var a = p.armed; a.aimPoint = chest; losT -= dt; if (losT <= 0) { losT = Random.Range(.15f, .28f); los = d < 70 && Sees(chest); if (los && side == Side.Cop) seenCop = Time.time; } seen = los ? seen + dt : Mathf.Max(0, seen - dt * 2); coverCd -= dt;
        if (cover.HasValue) { coverT -= dt; float cd = Flat(cover.Value - pos).magnitude; if (cd > .7f && coverT > 0) { a.aiming = false; body.crouch = false; Walk(cover.Value, 4.8f, .55f, dt); return; } if (coverT > 0 && (a.reloadT > 0 || p.HurtAgo < 1.4f || Mathf.Repeat(coverT, 2.6f) > 1.3f)) { body.crouch = true; a.aiming = false; p.Strafe(Vector3.zero, 0, v, dt); return; } if (coverT <= 0) { cover = null; coverCd = Random.Range(3f, 7f); } }
        if (!cover.HasValue && coverCd <= 0 && d < 45 && (p.HurtAgo < 1 || a.reloadT > .5f || seen > 1.2f && Random.value < dt * 1.5f) && FindCover(pos, chest, out var c)) { cover = c; coverT = Random.Range(4f, 8f); return; }
        body.crouch = false; if (!los || d > 38) { a.aiming = los; Walk(tp, d > 18 ? 5.2f : 3.6f, 2.5f, dt); return; }
        a.aiming = true; strafeT -= dt; if (strafeT <= 0) { strafeT = Random.Range(.8f, 2.1f); strafeS = Random.value < .5f ? -1 : 1; } Vector3 mv = Vector3.zero; float sp = 0; if (!cover.HasValue) { if (d > 20) { mv = v.normalized; sp = 2.6f; } else if (d < 5) { mv = -v.normalized; sp = 1.8f; } else if (strafeT > 1) { mv = Vector3.Cross(Vector3.up, v.normalized) * strafeS; sp = 1.3f; } } p.Strafe(mv, sp, v, dt);
        if (seen > .45f && Clear(a.MuzzlePos, chest - a.MuzzlePos) && p.ShootAt(chest, (side == Side.Cop ? 2.9f : 3.6f) + ts * .18f + (d > 28 ? .7f : 0), side == Side.Cop ? .36f : foePlayer ? .24f : .34f, dt, ride)) { shotAt = Time.time; scene?.OnShot(this); }
    }
    bool FindCover(Vector3 pos, Vector3 threat, out Vector3 best)
    {
        best = pos; float bs = 1e9f; for (int i = 0; i < 12; i++) { float an = i * 51.4f + Random.value * 20, r = 1.6f + i * .5f; var q = pos + Quaternion.Euler(0, an, 0) * Vector3.forward * r; if (!Aliens.Ground(q, Mathf.Max(0, pos.y), out var g) || Flat(threat - g).magnitude < 5 || !Physics.Linecast(g + Vector3.up * .7f, threat, Ped.SOLID, QueryTriggerInteraction.Ignore)) continue; float s = r + (Physics.Linecast(g + Vector3.up * 1.5f, threat, Game.GroundMask, QueryTriggerInteraction.Ignore) ? 3 : 0); if (s < bs && Ped.Open(pos, g)) { bs = s; best = g; } } return bs < 1e8f;
    }
    void FistFight(float dt)
    {
        if (foePlayer ? G.busy : !foe || foe.Dead) { p.Halt(); return; } Target(out var tp, out _, out _); var v = Flat(tp - Pos); float d = v.magnitude; punchT -= dt; if (d > 1.3f) { Walk(tp, d > 4 ? 5 : 2.6f, 1.15f, dt); return; } p.Turn(tp, dt * 2); p.pace = 0; body.Locomote(0); if (punchT > 0) return; punchT = Random.Range(.8f, 1.5f); bool left = Random.value < .5f; body.Guard(1.8f); body.Act(Random.value < .25f ? "Hook" : left ? "Jab" : "Cross", 1.1f, .06f, .1f);
        if (foePlayer) { if (!G.player.IsDown) { Sfx.At(Sfx.Punch, G.PlayerPos + Vector3.up, .9f, 1, 25); G.HurtBullet(6, Pos); } } else if (foe && !foe.Down) { Ped.firing = p; foe.Punched(side == Side.Cop ? 6 : 9, v.normalized, false); Ped.firing = null; }
    }
    // after somebody on foot: whoever runs gets tired, whoever is caught goes down
    void Chase(float dt)
    {
        if (!foe || foe.Dead || foe.st == Ped.State.Ride) { Stand(); return; } var tp = foe.Down ? foe.Center : foe.transform.position; var v = Flat(tp - Pos); float d = v.magnitude; if (p.armed) p.armed.aiming = false; if (d > 1.2f) { Walk(tp, d < 3 ? 6 : 5.75f, 1, dt); return; } p.Halt(); p.Turn(tp, dt * 2); if (foe.Down) return; var x = Of(foe); if (x && x.gaveUp) return; body.Act("Jab", 1.2f, .05f, .1f); Sfx.At(Sfx.Fall, tp + Vector3.up, .8f, 1, 30); foe.Knock(v.normalized * 2.4f, Vector3.zero); if (x) x.Caught();
    }
    public void Caught() { if (gaveUp) return; gaveUp = true; if (Armed) { G.DropWeapon(p.gun, Pos + transform.forward); p.Holster(); p.gun = Gun.Fists; } DropBag(); Say(CrimeLines.CAUGHT); wantsOut = false; Set(Act.Stand); }
    // away from the police, round corners, until out of breath
    void Flee(float dt)
    {
        stamina = Mathf.MoveTowards(stamina, 0, dt / 24); float sp = Mathf.Lerp(4.2f, 5.7f, stamina); bool calm = t > 14 && Time.time - seenCop > 9; if (calm) sp = 1.6f;      // nobody behind him: as if nothing had happened
         if (p.armed) p.armed.aiming = false; loopT -= dt;
        if (!run.HasValue || loopT <= 0 || Flat(run.Value - Pos).magnitude < 3)
        {
            loopT = 7; var from = Threat(); var away = Flat(Pos - from); if (away.sqrMagnitude < .5f) away = transform.forward; Vector3 best = Pos + away.normalized * 30; float bs = -1e9f; for (int i = 0; i < 9; i++) { var q = Pos + Quaternion.Euler(0, (i - 4) * 26 + Random.Range(-9f, 9f), 0) * away.normalized * Random.Range(24f, 46f); if (!World.SnapToWalk(q, 40, out int w, out float s)) continue; q = World.walks[w].Eval(s, out _); q.y = World.CURB; float sc = Flat(q - from).magnitude - Mathf.Abs(i - 4) * 3 + (Physics.Linecast(from + Vector3.up * 1.6f, q + Vector3.up, Game.GroundMask, QueryTriggerInteraction.Ignore) ? 14 : 0); if (sc > bs) { bs = sc; best = q; } } run = best;
        }
        Walk(run.Value, sp, 1.5f, dt);
    }
    public Vector3 Threat() { Vector3 best = scene != null ? scene.pos : Pos - transform.forward; float bd = 1e9f; foreach (var c in all) if (c && c.side == Side.Cop && c.Alive && c.Able) { float d = Flat(c.Pos - Pos).magnitude; if (d < bd) { bd = d; best = c.Pos; } } if (scene != null) foreach (var u in scene.units) if (u.car) { float d = Flat(u.car.transform.position - Pos).magnitude; if (d < bd) { bd = d; best = u.car.transform.position; } } return best; }
    public CrimeMan Cop(float r) { CrimeMan b = null; foreach (var c in all) if (c && c.side == Side.Cop && c.Able && !c.Riding) { float d = Flat(c.Pos - Pos).magnitude; if (d < r) { r = d; b = c; } } return b; }
    // a few steps away, then the phone
    void Phone(float dt) { if (t < 2) { p.Stride(Flat(Pos - scene.pos).sqrMagnitude > .1f ? Flat(Pos - scene.pos) : transform.forward, 3.6f, dt); return; } p.Halt(); p.Turn(scene.pos, dt * .5f); Put(BodyPose.P.Call); if (t > 3 && panicT == 0) { panicT = 1; Say(CrimeLines.CALL); } if (t > 7.5f) { scene.Report(CrimeLines.Pick(CrimeLines.REASON), 1); Release(true); } }
}

// The arms of somebody in handcuffs, or of the officer who leads him: on top of whatever the body does.
[DefaultExecutionOrder(77)]
public class CrimeArms : MonoBehaviour
{
    public enum P { None, Cuffed, Grip, Reach } public P now; float w; HumanBody h; Transform uL, fL, hL, uR, fR, hR, chest, hips; public Transform at; GameObject cuffs; static Material steel;
    public static CrimeArms On(HumanBody b) { var a = b.GetComponent<CrimeArms>(); if (a) return a; a = b.gameObject.AddComponent<CrimeArms>(); a.h = b; a.uL = b.Bone("upperarm.L"); a.fL = b.Bone("forearm.L"); a.hL = b.Bone("hand.L"); a.uR = b.Bone("upperarm.R"); a.fR = b.Bone("forearm.R"); a.hR = b.Bone("hand.R"); a.chest = b.Bone("chest"); a.hips = b.Bone("hips"); return a; }
    public void Set(P p) { now = p; b = p == P.None ? b : p; } P b;
    static void IK(Transform a, Transform m, Transform z, Vector3 target, Vector3 pole, float w)
    {
        if (!a || !m || !z || w <= 0) return; float la = Vector3.Distance(a.position, m.position), lb = Vector3.Distance(m.position, z.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .003f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize(); float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var el = a.position + dir * x + pl * hh; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(m.position - a.position, el - a.position) * a.rotation, w); m.rotation = Quaternion.Slerp(m.rotation, Quaternion.FromToRotation(z.position - m.position, a.position + dir * d - m.position) * m.rotation, w);
    }
    void LateUpdate()
    {
        w = Mathf.MoveTowards(w, now == P.None ? 0 : 1, Time.deltaTime * 4); if (w <= 0 || !h || !h.anim || !h.anim.enabled || !hips || !uL || Boarding.Active(h)) { if (cuffs) cuffs.SetActive(false); return; } float k = Mathf.SmoothStep(0, 1, w), sc = h.hipHeight / .96f; Vector3 f = transform.forward, r = transform.right, u = transform.up;
        if (b == P.Cuffed)
        {
            var c = hips.position - f * .17f * sc + u * .07f * sc; IK(uR, fR, hR, c + r * .05f, -f + r * .9f, k); IK(uL, fL, hL, c - r * .05f, -f - r * .9f, k); if (!cuffs) { if (!steel) steel = Mats.Lit(new Color(.75f, .76f, .78f), .8f, 1); cuffs = new GameObject("cuffs"); var mb = new MB(); for (int s = -1; s <= 1; s += 2) for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6; mb.BoxC(new Vector3(s * .045f + Mathf.Cos(a) * .038f, Mathf.Sin(a) * .038f, 0), new Vector3(.012f, .012f, .016f)); } mb.BoxC(Vector3.zero, new Vector3(.03f, .008f, .008f)); mb.Build("steel", steel, cuffs.transform, false); cuffs.transform.SetParent(transform, true); } cuffs.SetActive(w > .6f); cuffs.transform.SetPositionAndRotation((hL.position + hR.position) * .5f, Quaternion.LookRotation(-u, -f));
        }
        else if (at && b == P.Grip) IK(uR, fR, hR, at.position, -u + r, k);
        else if (b == P.Reach) { var c = chest.position + (f * .42f - u * .25f) * sc; IK(uR, fR, hR, c + r * .09f, -u + r, k); IK(uL, fL, hL, c - r * .09f, -u - r, k); }
    }
    void OnDestroy() { if (cuffs) Destroy(cuffs); }
}

// Masks, hoods and bandanas.
public static class CrimeLook
{
    static Material black, red, white; static Mesh sock, cloth;
    // 0 a balaclava with eye holes, 1 a bandana over nose and mouth, 2 a plain white mask
    public static GameObject Mask(HumanBody b, int kind)
    {
        var head = b.Bone("head"); if (!head) return null; if (!black) { black = Mats.Lit(new Color(.02f, .02f, .023f), .08f); red = Mats.Lit(new Color(.35f, .03f, .03f), .1f); white = Mats.Lit(new Color(.86f, .85f, .82f), .35f); }
        var go = new GameObject("mask"); var mb = new MB(); Quaternion q = b.transform.rotation; Vector3 c = head.position + b.transform.up * .018f + b.transform.forward * .014f; float s = b.BodyScale; go.transform.SetPositionAndRotation(c, q);
        // rings of a head shape: half widths x and z by height; the face side is left open for the eyes
        float[] ys = { -.16f, -.12f, -.07f, -.02f, .03f, .08f, .115f, .135f }, xs = { .062f, .074f, .084f, .090f, .091f, .080f, .055f, .02f }, zs = { .080f, .100f, .112f, .116f, .112f, .098f, .066f, .025f }; int S = 24; int lo = kind == 0 ? 0 : 0, hi = kind == 0 ? ys.Length - 1 : 3;
        for (int i = lo; i < hi; i++) for (int j = 0; j < S; j++)
            {
                float a0 = j * Mathf.PI * 2 / S, a1 = (j + 1) * Mathf.PI * 2 / S; bool front = Mathf.Cos((a0 + a1) * .5f) > .55f; if (kind == 0 && front && i == 3) continue; if (kind != 0 && Mathf.Cos((a0 + a1) * .5f) < (kind == 1 ? -.2f : .1f)) continue;
                Vector3 P(int k, float a) => new Vector3(Mathf.Sin(a) * xs[k], ys[k], Mathf.Cos(a) * zs[k]) * 1.13f * s; mb.Quad(P(i, a0), P(i + 1, a0), P(i + 1, a1), P(i, a1)); mb.Quad(P(i, a1), P(i + 1, a1), P(i + 1, a0), P(i, a0));
            }
        mb.Build("cloth", kind == 0 ? black : kind == 1 ? red : white, go.transform, true, true); go.transform.SetParent(head, true); return go;
    }
}
