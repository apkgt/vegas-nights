using System.Collections.Generic;
using UnityEngine;

// Another player in this world: a body like everybody else's, moved by what arrives over the network. It is shown a moment late
// (about 120 ms) so that there is always a next position to move to; when one is missing it carries on for a quarter of a second.
[DefaultExecutionOrder(-20)]
public class NetBody : MonoBehaviour, IShootable
{
    public int id; public HumanBody body; public Armed armed; public PoseMsg now; public bool shown; public double born;
    readonly NetTrack<PoseMsg> track = new NetTrack<PoseMsg>(); public readonly NetClock clock = new NetClock(); LookMsg look; CapsuleCollider col; Rigidbody rb; Ragdoll rag; NetCar ride; int seat = -1; bool hidden, swim, air, slumped; bool first = true; float sinkY, stepAt, gap, blendT, clipEnd, fallV; Vector3 blend, lastP; string clip = ""; bool reloading; Gun gun; VoiceOut voice; Transform head; float emoteUntil, wakeT, hurtShown = 100;
    static Game G => Game.I; public bool Down => rag; public bool Seated => ride; public NetCar Ride => ride; public int Seat => ride ? seat : -1; public float Gap => gap;
    public Vector3 At => ride ? ride.car.transform.position : rag ? rag.Center : transform.position; public Vector3 Head => head ? head.position : transform.position + Vector3.up * 1.65f; public Vector3 Chest => rag ? rag.Center : transform.position + Vector3.up * (ride ? .75f : 1.15f);
    public string Name => Online.net != null ? Online.net.NameOf(id) : ""; public float Speed { get; private set; }

    public static Outfit Wear(LookMsg l) => new Outfit { skin = l.skin, shirt = l.shirt, pants = l.pants, shoes = l.shoes, sole = l.sole, hair = l.hair, lips = l.lips, iris = l.iris, beard = l.beard, style = l.style, pooled = false };
    public static LookMsg From(Outfit o, int variant) => new LookMsg { skin = o.skin, shirt = o.shirt, pants = o.pants, shoes = o.shoes, sole = o.sole, hair = o.hair, lips = o.lips, iris = o.iris, beard = o.beard, style = (byte)Mathf.Clamp(variant, 0, 3) };
    public static NetBody Make(int id, LookMsg l, Vector3 p, float yaw)
    {
        var h = HumanBody.Create(PeopleLook.Female(l.style), Wear(l), p, yaw); h.name = "Player " + id; var b = h.gameObject.AddComponent<NetBody>(); b.id = id; b.body = h; b.look = l; b.born = Wire.Now; Small(h, Wear(l)); NetMoves.Hero(h); b.Setup(); return b;
    }
    // the close-up texture of the own player is far too big for eight people
    static void Small(HumanBody h, Outfit o) { int size = Gfx.Q >= 3 ? 2048 : Gfx.Q >= 1 ? 1024 : 512; var rt = h.mat ? h.mat.GetTexture("_BaseMap") as RenderTexture : null; if (!rt || rt.width <= size) return; if (RenderTexture.active == rt) RenderTexture.active = null; rt.Release(); rt.width = rt.height = size; rt.Create(); PeopleLook.Compose(h.variant, o, size, rt); }
    void Setup()
    {
        Game.SetLayer(gameObject, Game.LPed); col = gameObject.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, .9f, 0); col.height = 1.95f; col.radius = .42f; col.isTrigger = true; rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.mass = 75; armed = Armed.On(body); head = body.Bone("head"); Show(false);
    }
    public void Dress(LookMsg l) { if (look.Same(l)) return; look = l; if ((int)l.style == body.variant) { body.SetOutfit(Wear(l)); return; } Online.Remake(id); }
    void Show(bool on) { if (shown == on && !first) return; shown = on; body.SetVisible(on && !hidden); if (armed) armed.Show(on && !hidden); if (col && !ride && !rag) col.enabled = on; }

    // ------------------------------------------------------------------ what arrives
    public void Take(PoseMsg p) { clock.Heard(Wire.Now, p.t); track.Add(p.t, p); }
    bool Sample(float dt)
    {
        if (!track.Look(clock, Wire.Now, dt, Online.DELAY, out var a, out var b, out float f, out float h, out float over)) return false; gap = Mathf.Max(0, over);
        // nothing newer: carry on for a moment, then stand
        if (h <= 0) { now = a; if (over > 0 && a.car == 0) { now.p = a.p + a.v * Mathf.Min(over, .25f); if (over > .25f) now.v = Vector3.zero; } return true; }
        now = f < .5f ? a : b; if (NetTrack<PoseMsg>.Jumped(a.p, a.v, b.p, b.v, h, 3 + 8 * h)) { now.p = f < .999f ? a.p : b.p; return true; }
        now.p = h < .4f ? NetTrack<PoseMsg>.Curve(a.p, a.v, b.p, b.v, h, f) : Vector3.Lerp(a.p, b.p, f); now.v = Vector3.Lerp(a.v, b.v, f); now.yaw = Mathf.LerpAngle(a.yaw, b.yaw, f); now.aimYaw = Mathf.LerpAngle(a.aimYaw, b.aimYaw, f); now.aimPitch = Mathf.Lerp(a.aimPitch, b.aimPitch, f); return true;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime; if (dt > .25f) dt = .25f; if (!Sample(dt)) return; bool inCar = now.car != 0; if (first) { transform.SetPositionAndRotation(now.p, Quaternion.Euler(0, now.yaw, 0)); lastP = now.p; hurtShown = now.hp; NetMoves.Moved(body); }
        // a car we have not heard of yet (or one nobody can share): stay out of sight until it is there
        var c = inCar ? Online.CarOf(now.car) : null; bool lost = inCar && !c; hidden = now.Is(NetBit.HIDDEN) || lost || c && c.car && c.car.tracked; Show(true); if (first) first = false; else if (body && wasHidden != hidden) { body.SetVisible(!hidden); if (hidden) armed.Show(false); } wasHidden = hidden;
        if (inCar && c && c.car && !c.car.dead && !c.car.Sinking) Sit(c, now.seat); else { if (ride) GetOut(); if (lost) { if (rag) Mend(); Move(now.p, now.yaw); } else Foot(dt); }
        Arms(dt); Emotes(); if (hurtShown - now.hp > 14 && !now.Is(NetBit.DOWN) && armed.gun != Gun.Fists) armed.Kick(.5f); hurtShown = now.hp;
    }
    bool wasHidden;
    void Move(Vector3 p, float yaw) { transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0)); NetMoves.Moved(body); }

    // ------------------------------------------------------------------ on foot
    void Foot(float dt)
    {
        bool down = now.Is(NetBit.DOWN); if (down) { if (!rag) Fall(); else Lie(dt); return; } if (rag) { if ((rag.Center - now.p).sqrMagnitude > 7 * 7) Mend(); else { if (!rag.Rising) rag.GetUp(Up); return; } }
        // still climbing out of a car: that motion moves the body
        if (NetMoves.AtDoor(body)) { if ((now.p - transform.position).sqrMagnitude < 16) { lastP = now.p; return; } NetMoves.Stop(body); }
        float jump = (now.p - lastP).magnitude; if (jump > 8) { blendT = 0; NetMoves.Moved(body); } lastP = now.p; var p = now.p; if (blendT > 0) { blendT -= dt; float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01(blendT / .45f)); p += blend * k; }
        bool sw = now.Is(NetBit.SWIM); if (sw != swim) { NetMoves.Swim(body, sw); Fx.Splash(p, 1); Sfx.At(Sfx.Splash, p, .6f, 1, 50); } swim = sw; sinkY = Mathf.MoveTowards(sinkY, swim ? -1.30f + Mathf.Sin(Time.time * 2.1f) * .035f : 0, dt * 2.6f); p.y += sinkY; var hv = now.v; hv.y = 0; float sp = hv.magnitude; if (gap > .25f) sp = 0; Speed = Mathf.Lerp(Speed, sp, 1 - Mathf.Exp(-dt * 14)); if (Speed < .18f) Speed = 0;
        bool wasAir = air; air = now.Is(NetBit.AIR) && !swim; if (air && !wasAir) { fallV = 0; NetMoves.Jump(body, Speed > 2.2f); } else if (!air && wasAir) { NetMoves.Land(body, -fallV); if (!NetMoves.New(body)) Invoke(nameof(Straight), .13f); Sfx.At(Sfx.Step, p, .35f, .9f, 22); } if (air) fallV = Mathf.Min(fallV, now.v.y); NetMoves.Air(body, !air, now.v.y); if (clipEnd > 0 && Time.time > clipEnd) { clipEnd = 0; clip = ""; }
        body.crouch = now.Is(NetBit.CROUCH); transform.position = p; if (swim && Speed > .4f) { wakeT -= dt; if (wakeT <= 0) { wakeT = .16f; Fx.Wake(new Vector3(p.x, now.p.y, p.z), hv); if (Random.value < .22f) Sfx.At(Sfx.Swim, p, .45f, Random.Range(.9f, 1.1f), 30); } }
        bool aim = now.Is(NetBit.AIM) && !swim; if (aim) Ped.LegAim(transform, body, hv, now.Aim, air ? 0 : Speed, dt); else { transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, now.yaw, 0), Mathf.Min(1, dt * 18)); if (clip.Length == 0 || Speed > 2.4f && !air) body.Locomote(swim ? Mathf.Min(1.1f, Speed) : air ? 0 : Speed); }
        // footsteps
        if (!swim && !air && Speed > .6f && (G.cam.transform.position - p).sqrMagnitude < 18 * 18) { stepAt += Speed * dt; float len = body.crouch ? .62f : Speed < 2.2f ? .72f : 1.15f; if (stepAt > len) { stepAt = 0; bool soft = Mathf.Abs(p.x) > World.BX || Mathf.Abs(p.z) > World.BZ; Sfx.At(soft ? Sfx.StepDirt : Sfx.Step, p, body.crouch ? .07f : Mathf.Lerp(.16f, .42f, (Speed - 1) / 5f), Random.Range(.9f, 1.1f) * (body.female ? 1.1f : 1), 20); } }
    }
    void Straight() { if (body && !NetMoves.New(body)) Planted.On(body).Dip(0, .28f); }
    // knocked over: a ragdoll of our own, pulled gently to where theirs lies
    void Fall() { NetMoves.Stop(body); body.crouch = false; armed.aiming = false; clip = ""; transform.position = now.p; lastP = now.p; var v = now.v; v.y = Mathf.Max(v.y, .6f); rag = Ragdoll.Go(body, v, Random.insideUnitSphere * 2); Sfx.At(Sfx.Fall, now.p, .6f, Random.Range(.9f, 1.1f), 40, .3f); }
    void Lie(float dt)
    {
        lastP = now.p; var d = now.p + Vector3.up * .25f - rag.Center; if (d.sqrMagnitude > 9 * 9) { Mend(); transform.position = now.p; rag = Ragdoll.Go(body, Vector3.zero, Vector3.zero); return; } if (!rag.Rising && d.sqrMagnitude > .7f * .7f) { var r = rag.Nearest(rag.Center); if (r) r.linearVelocity = Vector3.Lerp(r.linearVelocity, Vector3.ClampMagnitude(d * 2.2f, 6), Mathf.Min(1, dt * 5)); }
        if (now.Is(NetBit.RISE) && !now.Is(NetBit.DEAD) && !rag.Rising) rag.GetUp(Up);
    }
    void Up() { if (!this) return; rag = null; col.enabled = true; blend = transform.position - now.p; blend.y = 0; if (blend.magnitude > 4) blend = Vector3.zero; blendT = .45f; }
    // straight back on the feet (respawned somewhere else, or sits in a car)
    void Mend() { if (!rag) return; DestroyImmediate(rag); rag = null; foreach (var d in body.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>()) d.gameObject.SetActive(false); body.anim.enabled = true; body.SetOffscreen(false); body.Play("Sit", 0); body.Play("Idle", 0); col.enabled = true; blendT = 0; }

    // ------------------------------------------------------------------ in a car
    void Sit(NetCar c, int s)
    {
        if (rag) Mend(); if (ride != c || seat != s)
        {
            if (ride) GetOut(); ride = c; seat = s; col.enabled = false; rb.detectCollisions = false; body.crouch = false; clip = ""; NetMoves.Stop(body); var p0 = transform.position; var q0 = transform.rotation; var at = Ped.SeatAt(c.car, s); var d = c.car.driver; if (s == 0) c.car.driver = body; c.car.Seat(body, at); c.car.driver = d; NetMoves.Moved(body); if (hidden || !NetMoves.In(body, c.car, at, p0, q0, s >= 2)) { Sfx.At(Sfx.DoorOpen, c.car.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, c.car.transform.position, .8f, Random.Range(.95f, 1.05f), 40, .6f); } armed.Show(false); if (c.car.tracked) body.SetVisible(false);
        }
        Speed = 0; lastP = now.p; if (now.Is(NetBit.DEAD) && !slumped) { slumped = true; body.Slump(); } else if (!now.Is(NetBit.DEAD) && slumped) Unslump();
    }
    void Unslump() { slumped = false; var s = body.GetComponent<Slumped>(); if (s) Destroy(s); }
    // quick: at once, without opening doors
    public void GetOut(bool quick = false)
    {
        if (!ride) return; var c = ride; int s = seat; ride = null; seat = -1; NetMoves.Stop(body); var sp = transform.position; var sq = transform.rotation; if (slumped) Unslump(); transform.SetParent(null, true); body.SetShadows(true); body.SetVisible(shown && !hidden); rb.detectCollisions = true; col.enabled = shown; if (now.car == 0) { Move(now.p, now.yaw); lastP = now.p; } else if (c && c.car) Move(c.car.transform.position + c.car.transform.right * (c.car.halfWidth + .8f), transform.eulerAngles.y); else Move(now.p, now.yaw);
        armed.Show(shown && !hidden); if (!quick && shown && !hidden && c && c.car && !c.car.dead && now.car == 0 && !now.Is(NetBit.DOWN) && (now.p - c.car.transform.position).sqrMagnitude < 16 && NetMoves.Out(body, c.car, Ped.SeatAt(c.car, s), sp, sq, s >= 2)) return; body.Play("Idle", .1f); if (c && c.car) { Sfx.At(Sfx.DoorOpen, c.car.transform.position, .7f, 1, 40); Sfx.At(Sfx.DoorClose, c.car.transform.position, .8f, Random.Range(.95f, 1.05f), 40, .7f); }
    }

    // ------------------------------------------------------------------ weapon, punches, clips, words
    void Arms(float dt)
    {
        var g = (Gun)now.gun; if (g != gun) { gun = g; armed.Equip(g); if (g != Gun.Fists && (G.cam.transform.position - transform.position).sqrMagnitude < 400) Sfx.At(Sfx.Dry, transform.position, .3f, .8f, 14); } bool aim = now.Is(NetBit.AIM) && !rag && !swim; armed.aiming = aim; armed.aimPoint = (ride ? Head : transform.position + Vector3.up * 1.45f) + now.Aim * 30; armed.Show(shown && !hidden && !swim && (!ride || aim));
        bool rel = now.Is(NetBit.RELOAD); if (rel && !reloading) { var d = Combat.Def(g); if (d.reload > 0) { armed.reloadT = d.reload; var rc = g == Gun.Shotgun ? Sfx.ReloadShotgun : d.longGun && g != Gun.Smg ? Sfx.ReloadRifle : Sfx.Reload; Sfx.At(rc, transform.position + Vector3.up, .6f, Sfx.Fit(rc, d.reload), 25); } } reloading = rel;
    }
    // a clip of theirs that the legs do not choose by themselves; blows go on top of whatever the legs do
    public void Clip(string name, bool once)
    {
        if (rag || ride || !shown) return; if (once && Online.IsBlow(name)) { if (NetMoves.Act(body, name)) return; if (Speed < 1.2f && body.Has(name) && !NetMoves.New(body)) { clip = name; clipEnd = Time.time + .5f; body.PlayOnce(name, .09f); } else armed.Punch(); return; }
        if (name.Length > 0 && !body.Has(name)) name = ""; clip = name; clipEnd = 0; if (name.Length == 0) body.Locomote(Speed); else if (once) body.PlayOnce(name, .09f); else body.Play(name, .2f);
    }
    public void Emote(int k) { if (k < 0 || k >= Online.EMOTES.Length || rag) return; var e = Online.EMOTES[k]; var bp = BodyPose.On(body); bp.at = transform.position + Vector3.up * 1.5f + now.Aim * 20; bp.Set(e.pose, e.secs); emoteUntil = Time.time + e.secs; }
    void Emotes()
    {
        var bp = body.GetComponent<BodyPose>(); var want = ride || rag || Time.time < emoteUntil ? BodyPose.P.None : now.Is(NetBit.CALL) ? BodyPose.P.Call : now.Is(NetBit.FILM) ? BodyPose.P.Film : now.Is(NetBit.PHONE) ? NetMoves.Read : BodyPose.P.None; if (want != phone) { if (want != BodyPose.P.None) BodyPose.On(body).Set(want); else if (bp && bp.Now == phone) bp.Set(BodyPose.P.None); phone = want; }
        if (bp && Time.time < emoteUntil && (Speed > .8f || rag || ride || now.Is(NetBit.AIM))) { emoteUntil = 0; bp.Set(BodyPose.P.None); }
    }
    BodyPose.P phone = BodyPose.P.None;
    // they said something aloud: the same recording, from their mouth
    public float Say(string text)
    {
        if (!Options.Voices || !head || (G.cam.transform.position - transform.position).sqrMagnitude > 45 * 45) return 0; var clip = Voice.Find("you", text); if (!clip) return 0; if (!voice) voice = new GameObject("voice of player " + id).AddComponent<VoiceOut>(); voice.Play(clip, head, body.female ? 1.18f : .93f + id * .022f, 1, false, false); Mouth.Talk(body, voice.Source); return clip.length;
    }
    public bool Talking => voice && voice.Busy;
    // one trigger pull of theirs, seen and heard
    public void Fired(ShotMsg s)
    {
        var d = Combat.Def((Gun)s.gun); if (d == null) return; var m = s.m; if (!ride && armed.gun == (Gun)s.gun && (armed.MuzzlePos - m).sqrMagnitude < 9) m = armed.MuzzlePos; var dir = s.n > 0 ? (s.e0 - m).normalized : transform.forward; if (dir.sqrMagnitude < .1f) dir = transform.forward; armed.Kick(d.kick); Fx.Muzzle(m, dir, s.quiet ? d.muzzle * .22f : d.muzzle); Sfx.At(s.quiet ? Sfx.Punch : d.snd, m, s.quiet ? .5f : .75f, (s.quiet ? 1.7f : d.pitch) * Random.Range(.95f, 1.05f), s.quiet ? 40 : d.hear); if ((Gun)s.gun == Gun.Shotgun) Sfx.At(Sfx.Pump, m, .6f, 1, 25, .34f);
        for (int i = 0; i < s.n; i++)
        {
            var e = s.End(i); var v = e - m; float len = v.magnitude; if (len < .3f) continue; v /= len; Fx.Tracer(m, e); if (Online.FleshAt(e, id)) { Fx.Blood(e, v, .8f, null); continue; }
            if (Physics.Raycast(e - v * .6f, v, out var h, 1.2f, Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp, QueryTriggerInteraction.Ignore)) { Fx.Impact(h, v); if (Random.value < .25f) Sfx.At(h.collider.gameObject.layer == Game.LCar ? Sfx.Clang : Sfx.Ricochet, h.point, .45f, Random.Range(.85f, 1.2f), 60); }
        }
    }

    // ------------------------------------------------------------------ our rounds meet them: the shooter decides, their computer applies it
    public bool Bullet(Vector3 from, Vector3 dir, float range, float dmg, bool fx, out Vector3 pt)
    {
        pt = from; if (!shown || hidden || ride || rag || !body.HitTest(from, dir, range, out var bone, out pt, out float mult)) return false; bool hurts = Online.CanHurt(id);
        if (fx) { if (hurts) { Fx.Blood(pt, dir, mult > 2 ? 1.7f : 1f, bone); Sfx.At(Sfx.Flesh, pt, .8f, Random.Range(.9f, 1.1f), 45); } else Sfx.At(Sfx.Ricochet, pt, .25f, 1.3f, 20); }
        if (hurts) { Online.AddHit(id, dmg * mult, pt, dir, Limb(bone, mult)); G.hud.HitMark(false); } return true;
    }
    public static byte Limb(Transform bone, float mult) { if (mult > 2) return 1; string b = bone ? bone.name : ""; return b.StartsWith("upper") || b.StartsWith("fore") || b.StartsWith("hand") ? (byte)2 : b.StartsWith("thigh") || b.StartsWith("shin") || b.StartsWith("foot") ? (byte)3 : (byte)0; }
    void IShootable.Bullet(float dmg, Vector3 at, bool byPlayer) { }
    void IShootable.Blast(float power, bool byPlayer) { if (byPlayer && Online.CanHurt(id)) G.hud.HitMark(false); }      // their own computer works out what a blast does to them
    void OnDestroy() { if (voice) Destroy(voice.gameObject); }
}
