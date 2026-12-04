using UnityEngine;
using UnityEngine.InputSystem;

// On-foot third-person controller, weapons, and getting in and out of vehicles (including carjacking and bailing out). Speeds up and stops
// with weight, jumps from bent knees, lands in a dip, climbs over low walls; the body itself is moved by HumanBody and Mover.
public partial class Player : MonoBehaviour
{
    public HumanBody body; public CharacterController cc; public Car car; public Outfit outfit; public Armed armed;
    public bool Passenger { get; private set; } public bool Driving => car != null && !Passenger; public bool InCar => car != null; public bool Grounded => grounded; public bool IsDown => rag != null; public float sprintBoost; public float Speed { get; private set; }
    public bool crouching; Vector3 launch; public void Launch(Vector3 v) => launch = v; Vector3 vel; float bodyYaw; bool grounded; public bool Swimming { get; private set; } float sinkY, wakeT; Ragdoll rag; bool dying, rising; float downT;

    // arsenal, indexed by Gun
    public readonly bool[] has = new bool[Combat.COUNT]; public readonly int[] clip = new int[Combat.COUNT], ammo = new int[Combat.COUNT]; public Gun gun = Gun.Fists;
    public bool Aiming { get; private set; } public float Bloom { get; private set; } public Ped Target { get; private set; } public bool Reloading => reloadT > 0;
    public float lastShot = -9; float jumpT, landT, airT, fallV; bool wasGround = true, again; int combo; float comboT, lungeT, lungeV; Vector3 lungeD; float aimHold, shotT, reloadT, punchT, throwT; Vector3 throwV; public Vector3 AimPoint { get; private set; }
    // the automated test drives these (its input devices are off)
    [System.NonSerialized] public bool ctlAim, ctlFire, ctlFirePressed, ctlAimPressed; [System.NonSerialized] public Vector3? ctlAt; [System.NonSerialized] public Vector3 ctlMove; [System.NonSerialized] public float stroll, testPace;      // stroll: no faster than this (hand in hand), unless you sprint; testPace: the same, for the automated test

    public static Player Create(Vector3 pos, float yaw)
    {
        var go = new GameObject("Player"); go.transform.position = pos;
        var p = go.AddComponent<Player>();
        p.cc = go.AddComponent<CharacterController>(); p.cc.height = 1.8f; p.cc.radius = .3f; p.cc.center = new Vector3(0, .92f, 0); p.cc.stepOffset = .35f; p.cc.slopeLimit = 50;
        p.outfit = Outfit.Hero();
        p.body = HumanBody.Create(false, p.outfit, pos, yaw); p.body.transform.SetParent(go.transform, false); p.body.transform.localPosition = Vector3.zero; p.body.transform.localRotation = Quaternion.identity; p.body.SetStyle(MotionStyle.Player(false)); p.body.close = true;
        p.bodyYaw = yaw; Game.SetLayer(go, Game.LPlayer); p.armed = Armed.On(p.body); p.has[0] = true; p.Give(Gun.Pistol, 60); p.Select(Gun.Fists);
        return p;
    }

    static Keyboard K => Keyboard.current; static Mouse M => Mouse.current;
    static bool Held(Key k) => K != null && K[k].isPressed && !Phone.Takes(k);
    static bool Down(Key k) => K != null && K[k].wasPressedThisFrame && !Phone.Takes(k);
    bool MouseOk => M != null && Game.I.MouseFree && lockAge > .15f && !Phone.TakesMouse; float lockAge;

    // ------------------------------------------------------------------ arsenal
    public void Give(Gun g, int rounds)
    {
        int i = (int)g; has[i] = true; ammo[i] += rounds; var d = Combat.Def(g); if (g != Gun.Fists && !d.thrown && clip[i] == 0) { int n = Mathf.Min(d.mag, ammo[i]); clip[i] = n; ammo[i] -= n; }
    }
    public void Select(Gun g) { if (!Arsenal.Usable(this, g)) return; Arsenal.Took(g); if (g != gun) { reloadT = 0; armed.reloadT = 0; shotT = .25f; if (g != Gun.Fists) Sfx.Play(Sfx.Dry, .5f, .8f); } gun = g; armed.Equip(g); }
    static Gun[] order; void Cycle(int dir) { if (order == null) { var l = new System.Collections.Generic.List<Gun>(); foreach (var g in Arsenal.GROUPS) if (g != null) l.AddRange(g); order = l.ToArray(); } int n = order.Length, i = System.Array.IndexOf(order, gun); for (int k = 0; k < n; k++) { i = (i + dir + n) % n; if (Arsenal.Usable(this, order[i])) { Select(order[i]); return; } } }
    // what the unusual weapons need from the hands
    public void Ready(float t) => aimHold = Mathf.Max(aimHold, t); public void Reload() => StartReload(); public void Bang() => lastShot = Time.time; public bool Cooled => shotT <= 0; public void Cool(float t) => shotT = t;
    public void Confiscate() { for (int i = 1; i < Combat.COUNT; i++) { has[i] = false; clip[i] = ammo[i] = 0; } Select(Gun.Fists); }
    void StartReload() { var d = Combat.Def(gun); int i = (int)gun; if (reloadT > 0 || d.mag <= 1 && clip[i] > 0 || clip[i] >= d.mag || ammo[i] <= 0) return; reloadT = d.reload; armed.reloadT = d.reload; var rc = gun == Gun.Shotgun ? Sfx.ReloadShotgun : d.longGun && gun != Gun.Smg ? Sfx.ReloadRifle : Sfx.Reload; Sfx.Play(rc, .8f, Sfx.Fit(rc, d.reload)); }
    void TickGun(float dt)
    {
        if (shotT > 0) shotT -= dt; if (aimHold > 0) aimHold -= dt; if (punchT > 0) punchT -= dt; if (comboT > 0) comboT -= dt; Bloom = Mathf.MoveTowards(Bloom, 0, dt * 5.5f);
        if (throwT > 0) { throwT -= dt; if (throwT <= 0) { var at = body.transform.position + Vector3.up * 1.55f + transform.forward * .4f + transform.right * .25f; if (throwGun == Gun.Sticky) Limpet.Throw(at, throwV, true); else if (throwGun == Gun.Singularity) Hole.Throw(at, throwV, true); else { Grenade.Throw(at, throwV, true); Game.I.ShotHeard(transform.position); } } }
        if (reloadT > 0) { reloadT -= dt; if (reloadT <= 0) { int i = (int)gun; var d = Combat.Def(gun); int n = Mathf.Min(d.mag - clip[i], ammo[i]); clip[i] += n; ammo[i] -= n; } }
    }
    void UpdateAim()
    {
        var G = Game.I; if (ctlAt.HasValue) { AimPoint = ctlAt.Value; Target = null; return; }
        var cam = G.cam.transform; var d = cam.forward; float start = Mathf.Max(.2f, Vector3.Dot(transform.position + Vector3.up * 1.4f - cam.position, d) + .25f); AimPoint = Combat.AimRay(cam.position + d * start, d, 320, car, out var t); Target = t;
    }
    bool FirePressed => ctlFirePressed || (MouseOk && M.leftButton.wasPressedThisFrame); bool FireHeld => ctlFire || ctlFirePressed || (MouseOk && M.leftButton.isPressed); bool AimHeld => ctlAim || (MouseOk && M.rightButton.isPressed);
    void Trigger()
    {
        var d = Combat.Def(gun); int i = (int)gun; bool pressed = FirePressed, held = FireHeld;
        if (gun == Gun.Fists) { if (pressed && !InCar) { if (punchT <= 0) Punch(); else if (punchT < .26f) again = true; } else if (again && punchT <= 0 && !InCar) { again = false; Punch(); } return; }
        if (d.thrown || d.style != GunStyle.Plain) { Exotic.Trigger(this, d, pressed, held); return; }
        if (!(d.auto ? held : pressed) && !(pressed && clip[i] == 0)) return; aimHold = 1.2f; if (reloadT > 0 || shotT > 0) return;
        if (clip[i] <= 0) { if (ammo[i] > 0) StartReload(); else if (pressed) { Sfx.Play(Sfx.Dry, .7f); shotT = .25f; } return; } lastShot = Time.time;
        queued = true;
    }
    bool queued;
    void Shoot()
    {
        // the shot leaves once the arms are up, from the real muzzle
        if (!queued) return; if (armed.AimW < .82f) return; queued = false; if (shotT > 0 || reloadT > 0) return; var d = Combat.Def(gun); int i = (int)gun; if (clip[i] <= 0) return; clip[i]--; shotT = 60f / d.rpm;
        var m = armed.MuzzlePos; var eye = InCar ? m : transform.position + Vector3.up * 1.45f; if (!InCar && Physics.Linecast(eye, m, out _, Game.GroundMask | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) m = eye;
        float sp = (Aiming ? d.aimSpread : d.spread) + Bloom + Speed * .16f + (InCar ? 1f : 0); Combat.Fire(d, m, (AimPoint - m).normalized, sp, 1, this, car, true); armed.Kick(d.kick); Game.I.rig.Kick(d.kick * (Aiming ? .75f : 1)); if (gun == Gun.Shotgun) Sfx.At(Sfx.Pump, m, .7f, 1, 25, .34f); Bloom = Mathf.Min(Bloom + d.kick * .42f, 3.6f); if (d.mag == 1 && ammo[i] > 0) StartReload();
    }
    // Four blows that follow each other: left, right, a hook, a kick. The body turns to whoever is in front and steps in.
    static readonly string[] BLOW = { "Jab", "Cross", "Hook", "Kick" }; static readonly float[] BLOW_RATE = { 1.20f, 1.25f, 1.20f, 1.15f }, BLOW_START = { .02f, .07f, .03f, .05f }, BLOW_HIT = { .11f, .16f, .19f, .25f }, BLOW_TIME = { .32f, .36f, .44f, .62f }, BLOW_DMG = { 1, 1.1f, 1.3f, 1.6f };
    void Punch()
    {
        crouching = body.crouch = false; combo = comboT > 0 ? (combo + 1) % 4 : 0; int c = combo; punchT = BLOW_TIME[c]; comboT = punchT + .55f; if (body.Has(BLOW[c]) && body.mover != null) { body.Guard(1.5f); body.Act(BLOW[c], BLOW_RATE[c], .06f, c == 3 ? .16f : .10f, false, BLOW_START[c]); } else if (body.Has("PunchR") && Speed < 1.2f) body.PlayOnce(c % 2 == 1 ? "PunchR" : "PunchL", .09f); else armed.Punch(); Ped best = null; float bd = 2.3f; var o = transform.position; var f = new Vector3(Mathf.Sin(Game.I.rig.yaw * Mathf.Deg2Rad), 0, Mathf.Cos(Game.I.rig.yaw * Mathf.Deg2Rad));
        foreach (var p in Ped.all) { if (!p || p.Dead || p.st == Ped.State.Knocked) continue; var v = p.transform.position - o; v.y = 0; float d = v.magnitude; if (d < bd && (d < .6f || Vector3.Dot(v / Mathf.Max(d, .01f), transform.forward) > .45f || Vector3.Dot(v / Mathf.Max(d, .01f), f) > .6f)) { bd = d; best = p; } }
        punchAt = best; lungeD = best ? Flat(best.transform.position - o).normalized : transform.forward; float gap = best ? Mathf.Clamp(bd - (c == 3 ? 1.05f : .85f), 0, .75f) : .12f; lungeT = BLOW_HIT[c]; lungeV = gap / lungeT;
        Online.Blow(BLOW[c], BLOW_HIT[c], BLOW_DMG[c]); if (best) StartCoroutine(Land(best, BLOW_HIT[c], BLOW_DMG[c])); else StartCoroutine(CarBlow(BLOW_HIT[c], BLOW_DMG[c], c == 3)); System.Collections.IEnumerator Land(Ped p, float wait, float k) { yield return new WaitForSeconds(wait); if (!p || p.Dead || IsDown) yield break; var v = Flat(p.transform.position - transform.position); if (v.magnitude > 1.8f) yield break; var pd = v.sqrMagnitude > .01f ? v.normalized : transform.forward; if (!Frozen.Strike(p, 30 * k, p.Center, pd * 3, true)) { p.Punched(Combat.Def(Gun.Fists).dmg * k * Armor.Punch, pd, true); if (Armor.Exo && p && !p.Dead && p.st != Ped.State.Knocked) p.Knock(pd * 7 + Vector3.up * 2.4f, Vector3.zero); } Game.I.rig.Kick(.25f * k); }
    }
    Ped punchAt; static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    Gun throwGun = Gun.Grenade; public void Toss(Gun g) { int gi = (int)g; if (ammo[gi] <= 0 || throwT > 0 || InCar) return; throwGun = g; ammo[gi]--; throwT = .16f; armed.Toss(); var o = transform.position + Vector3.up * 1.55f; var to = AimPoint - o; float dist = Mathf.Clamp(to.magnitude, 4, 34), v = Mathf.Sqrt(dist * 9.81f / Mathf.Sin(2 * 38 * Mathf.Deg2Rad)); to.y = 0; var f = to.normalized; throwV = f * v * Mathf.Cos(38 * Mathf.Deg2Rad) + Vector3.up * (v * Mathf.Sin(38 * Mathf.Deg2Rad) + Mathf.Clamp(AimPoint.y - o.y, -3, 4)); if (ammo[gi] <= 0 && gun == g && g != Gun.Sticky) Select(has[1] ? Gun.Pistol : Gun.Fists); }

    void Update()
    {
        var G = Game.I; float dt = Time.deltaTime; lockAge = G.MouseFree ? lockAge + Time.unscaledDeltaTime : 0;
        if (rag) { DownUpdate(dt); return; }
        if (holdT > 0) holdT -= dt; if (!G.started || G.menu || G.paused || G.busy || holdT > 0 || G.hud.Talking) { Aiming = false; armed.aiming = false; if (!InCar) Idle(dt); if (Driving) { car.throttle = 0; car.brakeHold = true; } return; }
        TickGun(dt);
        for (int gk = 1; gk <= 8; gk++) if (Down(Key.Digit1 + (gk - 1))) { if (gk == 1 && gun == Gun.Fists && Armor.hasShield) { Armor.stowed = !Armor.stowed; Sfx.Play(Sfx.Clang, .3f, .8f); } Select(Arsenal.Next(this, gk)); }
        if (MouseOk && !Phone.TakesWheel && !Exotic.Scoped) { float w = M.scroll.ReadValue().y; if (w > .1f) Cycle(-1); else if (w < -.1f) Cycle(1); }
        if (Passenger) RideUpdate(dt); else if (InCar) DriveUpdate(dt); else FootUpdate(dt);
        ctlFirePressed = ctlAimPressed = false;
    }
    void LateUpdate() { if (!rag && Game.I && !Game.I.menu && !Game.I.paused) { Shoot(); if (Game.I.started && !Game.I.busy) Exotic.Late(this, Time.deltaTime); } if (!rag && Game.I) Gaze(); }
    // no input: the body comes to a stop instead of freezing
    void Idle(float dt) { var bd = Boarding.Of(body); if (bd && bd.Rising) { Speed = 0; vel = Vector3.zero; return; } if (climbT > 0) { Climb(dt); return; } if (cc.enabled && dt > 0 && !Swimming && !cc.isGrounded && !Physics.Raycast(transform.position + Vector3.up * .1f, Vector3.down, .22f, Game.GroundMask, QueryTriggerInteraction.Ignore)) { vel.y -= 20 * Oddities.Weight * dt; jumpT = 0; cc.Move(vel * dt); grounded = wasGround = cc.isGrounded; if (grounded) { body.Landed(-vel.y); vel = Vector3.zero; } body.Air(grounded, vel.y); Speed = new Vector2(vel.x, vel.z).magnitude; return; } if (cc.enabled && dt > 0 && Speed > .05f && !Swimming) { var h = Vector3.MoveTowards(new Vector3(vel.x, 0, vel.z), Vector3.zero, 15 * dt); vel.x = h.x; vel.z = h.z; Speed = h.magnitude; cc.Move((h + Vector3.down * 3) * dt); var l = Quaternion.Inverse(transform.rotation) * h; body.Locomote(new Vector2(l.x, l.z)); } else { Speed = 0; body.Locomote(0); } body.Air(grounded, vel.y); }
    // the head follows the camera as far as a neck allows, or whoever the player talks to
    void Gaze()
    {
        var G = Game.I; if (!G.started || InCar && !Passenger || armed.Steady || Swimming || climbT > 0) { body.LookAt(null); return; } if (Talk.Active && Talk.ped) { body.LookAt(Talk.ped.transform.position + Vector3.up * 1.6f); return; } if (G.rig.overrideOn || !G.cam || Phone.IsOpen) { body.LookAt(null); return; } var cf = G.cam.transform.forward; float a = Mathf.Abs(Vector3.SignedAngle(transform.forward, Flat(cf), Vector3.up)); body.LookAt(a < 100 ? transform.position + Vector3.up * 1.62f + new Vector3(cf.x, Mathf.Clamp(cf.y + .16f, -.5f, .5f), cf.z) * 14 : (Vector3?)null, Mathf.Lerp(.8f, .45f, Speed / 6) * (a > 80 ? .6f : 1));
    }
    // a blow or a bullet
    public void Flinch(Vector3 from, float dmg) { if (InCar || rag) return; var d = Flat(transform.position - from); body.Hit(d.sqrMagnitude > .01f ? d : -transform.forward, Mathf.Clamp(dmg / 16f, .35f, 1.3f), Random.Range(.5f, .9f)); }

    void DriveUpdate(float dt)
    {
        Speed = 0; transform.position = car.transform.position; var bd = Boarding.Of(body);
        if (bd && bd.Entering && !Game.I.autoDrive) { car.throttle = 0; car.brakeHold = true; if (Held(Key.W) || Held(Key.UpArrow) || Held(Key.S) || Held(Key.DownArrow)) bd.Hurry(); armed.Show(false); if (Down(Key.F)) ExitCar(); return; }
        if (car.tracked) { UpdateAim(); Aiming = AimHeld || FireHeld; car.AimGun(AimPoint, dt, 48); if (FirePressed) car.FireCannon(true); if (AimHeld) car.FireMG(true, AimPoint, .7f); }
        else
        {
            // drive-by with one-handed guns
            bool can = Combat.Def(gun).oneHand; Aiming = can && AimHeld; if (Aiming || (can && FireHeld)) { UpdateAim(); if (Aiming) aimHold = Mathf.Max(aimHold, .2f); Trigger(); }
            bool up = can && aimHold > 0 && has[(int)gun]; armed.aiming = up; armed.aimPoint = AimPoint; armed.Show(up); if (!up) queued = false;
        }
        if (Game.I.autoDrive) return;
        float f = (Held(Key.W) || Held(Key.UpArrow) ? 1 : 0) - (Held(Key.S) || Held(Key.DownArrow) ? 1 : 0);
        float s = (Held(Key.D) || Held(Key.RightArrow) ? 1 : 0) - (Held(Key.A) || Held(Key.LeftArrow) ? 1 : 0);
        car.throttle = f; car.steer = Mathf.MoveTowards(car.steer, s, dt * (Mathf.Abs(s) > Mathf.Abs(car.steer) ? 3.2f : 6f));
        car.handbrake = Held(Key.Space); car.brakeHold = false;
        if (Down(Key.R)) { if (Vector3.Dot(car.transform.up, Vector3.up) < .5f) car.Unflip(); else StartReload(); }
        if (Down(Key.H)) Game.I.Horn(car); if (car.thr) { car.thr.boost = Held(Key.LeftShift) || Held(Key.RightShift); car.thr.lift = Held(Key.Q); }
        if (car.fly) { car.fly.up = Held(Key.Space) || Held(Key.E); car.fly.down = Held(Key.LeftCtrl) || Held(Key.RightCtrl) || Held(Key.Q); car.fly.boost = Held(Key.LeftShift) || Held(Key.RightShift); }
        if (Down(Key.F)) { if (car.fly && !car.fly.MayLeave()) { } else if (Mathf.Abs(car.Speed) < 7 && !(car.fly && car.fly.Airborne && car.fly.Altitude > 4)) ExitCar(); else Bail(); }
    }
    // sit in somebody else's car (taxi, friend): front right seat, or the back
    public void RideIn(Car c, bool back = true)
    {
        if (rag || !c || c.dead || InCar) return; car = c; Passenger = true; crouching = body.crouch = false; armed.aiming = false; armed.Show(false); queued = false; Aiming = false; cc.enabled = false; Game.I.hud.Prompt(null); if (!Boarding.Worth(c, transform.position)) { Sfx.At(Sfx.DoorOpen, c.transform.position, .8f, 1, 40); Sfx.At(Sfx.DoorClose, c.transform.position, .8f, 1, 40, .6f); } var s = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); var sp = new Vector3(-s.x, s.y + (back ? .02f : 0), back ? s.z - .86f : s.z); bool near = Boarding.Worth(c, transform.position); var p0 = body.transform.position; var q0 = body.transform.rotation; c.Seat(body, sp); if (near) Boarding.In(body, c, sp, p0, q0, back); Bus.Emit("ride.in", c);
    }
    // scenes: no input for a moment, be moved to a mark, turn to somebody
    float holdT; public void Hold(float t) { holdT = Mathf.Max(holdT, t); Game.I.hud.Prompt(null); }
    public void Nudge(Vector3 to, float dt) { if (InCar || rag || !cc.enabled) return; var d = to - transform.position; d.y = 0; if (d.magnitude > 8) { Teleport(new Vector3(to.x, transform.position.y, to.z), bodyYaw); return; } cc.Move(Vector3.ClampMagnitude(d, dt * 2.2f) + Vector3.down * dt * 3); }
    public void FaceTo(Vector3 p, float dt) { if (InCar || rag) return; var d = p - transform.position; if (d.x * d.x + d.z * d.z < .01f) return; bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 240 * dt); transform.rotation = Quaternion.Euler(0, bodyYaw, 0); }
    public void EndRide() { if (Passenger) ExitCar(true); }
    void RideUpdate(float dt) { Speed = 0; if (!car || car.dead) { ExitCar(true); return; } transform.position = car.transform.position; if (Down(Key.F) && car.rb.linearVelocity.magnitude < 4) { Bus.Emit("ride.left", car); ExitCar(); } }
    void Bail()
    {
        var v = car.rb.linearVelocity; var side = -car.transform.right; ExitCar(true); if (!IsDown) Collapse(v * .85f + side * 2.2f + Vector3.up * .6f, false); float k = v.magnitude; if (k > 9) Game.I.Hurt((k - 9) * 1.1f);
    }

    void FootUpdate(float dt)
    {
        var G = Game.I; UpdateAim(); var bd = Boarding.Of(body); if (bd && bd.Rising) { Speed = 0; vel = Vector3.zero; if (Held(Key.W) || Held(Key.A) || Held(Key.S) || Held(Key.D) || ctlMove.sqrMagnitude > .01f) bd.Hurry(1.5f); armed.aiming = false; armed.Show(false); G.hud.Prompt(null); return; }
        if (climbT > 0) { Climb(dt); return; }
        float yaw = G.rig.yaw * Mathf.Deg2Rad;
        Vector3 fw = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)), rt = new Vector3(fw.z, 0, -fw.x);
        float f = (Held(Key.W) || Held(Key.UpArrow) ? 1 : 0) - (Held(Key.S) || Held(Key.DownArrow) ? 1 : 0);
        float s = (Held(Key.D) || Held(Key.RightArrow) ? 1 : 0) - (Held(Key.A) || Held(Key.LeftArrow) ? 1 : 0);
        Vector3 move = fw * f + rt * s + ctlMove; if (move.sqrMagnitude > 1) move.Normalize();
        bool water = transform.position.y < .7f && World.Lake(transform.position); if (water != Swimming) { Swimming = water; body.Swim = water; if (water) { Fx.Splash(transform.position, 1.2f); Sfx.Play(Sfx.Splash, .7f); reloadT = 0; armed.reloadT = 0; } }
        bool shield = HumanShield.Active; if (Down(Key.H)) HumanShield.Key(this); else if (shield && gun == Gun.Fists && FirePressed) HumanShield.Let(true); bool isGun = gun != Gun.Fists && !Combat.Def(gun).thrown && !Swimming; if (shield && isGun) aimHold = Mathf.Max(aimHold, .2f); Aiming = isGun && AimHeld; if (Aiming) aimHold = Mathf.Max(aimHold, .12f); if (!Swimming && !(shield && gun == Gun.Fists)) Trigger(); bool up = isGun && aimHold > 0;
        if (Down(Key.R)) StartReload(); if (Down(Key.G)) { if (gun == Gun.Sticky && Limpet.Count > 0) Limpet.Detonate(); else Toss(Combat.Def(gun).thrown ? gun : Gun.Grenade); } if (reloadT <= 0 && isGun && clip[(int)gun] == 0 && ammo[(int)gun] > 0 && shotT <= 0) StartReload();
        if ((Down(Key.LeftCtrl) || Down(Key.X)) && !shield) crouching = !crouching; if (Swimming || Down(Key.Space) && crouching) crouching = false; body.crouch = crouching; float chh = crouching ? 1.25f : 1.8f; if (Mathf.Abs(cc.height - chh) > .01f && (crouching || !Physics.CheckSphere(transform.position + Vector3.up * 1.55f, .25f, Game.GroundMask, QueryTriggerInteraction.Ignore))) { cc.height = chh; cc.center = new Vector3(0, chh * .5f + .02f, 0); }
        bool sprint = (Held(Key.LeftShift) || Held(Key.RightShift)) && !up && !shield;
        float sp = (Swimming ? (sprint ? 2.5f : 1.5f) : up ? (Aiming ? 1.9f : 2.6f) : crouching ? (sprint ? 1.9f : 1.25f) : sprint ? 6.2f : 3.0f) * (sprintBoost > 0 ? 1.25f : 1f) * Armor.Pace * (Swimming ? 1 : Exotic.Walk);
        if (sprintBoost > 0) sprintBoost -= dt; if (stroll > 0 && !sprint && !Swimming) sp = Mathf.Min(sp, stroll); if (testPace > 0 && !sprint && !Swimming) sp = Mathf.Min(sp, testPace); if (shield) sp = Mathf.Min(sp, 1.6f);
        // weight: quick off the mark, a step or two to stop, slower through a turn and right after a hard landing; to run back the way you came
        // you first brake, then turn, and through a bend the body looks where it is really going
        Vector3 hv = new Vector3(vel.x, 0, vel.z), target = move * sp; bool going = move.sqrMagnitude > .01f; float hs = hv.magnitude; bool brake = going && grounded && !up && !Swimming && hs > 1.9f && Vector3.Dot(hv, move) < -.3f * hs; if (brake) target = Vector3.zero; float facing = going ? Mathf.Clamp01((Vector3.Dot(transform.forward, move) + .55f) / 1.3f) : 1; if (landT > 0) { landT -= dt; target *= Mathf.Lerp(1, .25f, Mathf.Clamp01(landT * 4)); } if (jumpT > 0) target *= .75f; if (punchT > .12f && gun == Gun.Fists) target *= .25f;
        float acc = Swimming ? 4.5f : !grounded ? 5 : !going ? (hs > 4 ? 14 : 13) : brake ? 15 : up ? 12 : Mathf.Lerp(8, 14, facing); hv = Vector3.MoveTowards(hv, target, acc * dt); if (lungeT > 0) { lungeT -= dt; if (grounded) hv = Vector3.Lerp(hv, lungeD * lungeV, .85f); if (lungeT <= 0) hv = Vector3.ClampMagnitude(hv, 1); }
        if (shield && !up) bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, G.rig.yaw, 300 * dt); else if (going && !up && punchT <= .1f) { float to = Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg; if (hs > 1.2f && grounded && !Swimming) { float vd = Mathf.Atan2(hv.x, hv.z) * Mathf.Rad2Deg, lead = brake ? 12 : Mathf.Lerp(180, 34, (hs - 1.2f) / 2.6f); to = vd + Mathf.Clamp(Mathf.DeltaAngle(vd, to), -lead, lead); } float off = Mathf.Abs(Mathf.DeltaAngle(bodyYaw, to)); bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, to, Mathf.Clamp(off * 10, 60, Swimming ? 200 : hs > 4.5f ? 430 : 620) * dt); }
        grounded = cc.isGrounded; if (grounded) { if (!wasGround && (airT > .12f || fallV < -2.6f)) { body.Landed(-fallV); if (fallV < -6.5f) landT = Mathf.Clamp((-fallV - 5) * .07f, .12f, .55f); } airT = 0; fallV = 0; } else { airT += dt; fallV = Mathf.Min(fallV, vel.y); } wasGround = grounded;
        if (grounded && vel.y < 0) { if (vel.y < -Mathf.Max(12, Armor.FallSafe, Oddities.FallSafe)) { Game.I.Hurt((-vel.y - 12) * 6); Collapse(new Vector3(hv.x, -2, hv.z), false); return; } vel.y = -2; }
        // first down with the arms back, then up; with a low wall in front: over it or onto it
        if (jumpT > 0) { jumpT -= dt; if (jumpT <= 0) { vel.y = 5.6f * Armor.Jump * Oddities.Leap; fallV = 0; grounded = false; body.Launch(hv.magnitude > 2.2f); } } else if ((grounded || airT < .1f) && Down(Key.Space) && !up && !shield && !Swimming && landT <= .2f) { if (TryClimb(going ? move : transform.forward)) return; jumpT = .15f; if (hs > 2.2f && body.mover != null) jumpT = body.mover.PushOffIn(); body.JumpPrep(); }      // running: off the leg that is behind
        body.Air(grounded && jumpT <= 0 || airT < .06f && vel.y <= 0, vel.y);
        vel.y -= 20 * Oddities.Weight * dt; vel.x = hv.x; vel.z = hv.z; Oddities.Fly(ref vel, grounded, dt); Speed = new Vector2(vel.x, vel.z).magnitude;
        if (launch.y > 0) { vel.y = launch.y; launch = Vector3.zero; }
        cc.Move(vel * dt); if (dt > 1e-4f && grounded) { var rv = cc.velocity; rv.y = 0; if (rv.magnitude + .6f < Speed) { hv = Vector3.MoveTowards(hv, rv, 45 * dt); vel.x = hv.x; vel.z = hv.z; Speed = hv.magnitude; } }      // what runs against a wall has no speed left
        Crowd.Refresh(); var shy = Crowd.PlayerPush(transform.position); if (shy.sqrMagnitude > .0025f && dt > 0) cc.Move((grounded ? shy + Vector3.down * 3 : shy) * dt);
        PushOutOfCars(); if (rag) return;
        var p = transform.position; var cl = p; World.Clamp(ref cl);
        if (cl != p) { p = cl; cc.enabled = false; transform.position = p; cc.enabled = true; }
        if (p.y < -20) { cc.enabled = false; transform.position = new Vector3(p.x, 5, p.z); cc.enabled = true; }
        sinkY = Mathf.MoveTowards(sinkY, Swimming ? -1.30f + Mathf.Sin(Time.time * 2.1f) * .035f : 0, dt * 2.6f); body.transform.localPosition = new Vector3(0, sinkY, 0); if (Swimming && Speed > .4f) { wakeT -= dt; if (wakeT <= 0) { wakeT = .16f; Fx.Wake(transform.position, hv); if (Random.value < .22f) Sfx.At(Sfx.Swim, transform.position, .45f, Random.Range(.9f, 1.1f), 30); } }
        armed.Show(!Swimming && !(Combat.Def(gun).thrown && ammo[(int)gun] <= 0 && throwT <= 0)); armed.aiming = up; armed.aimPoint = AimPoint; if (!up) queued = false;
        if (up) { Ped.LegAim(transform, body, hv, AimPoint - transform.position, hv.magnitude, dt); bodyYaw = transform.eulerAngles.y; }
        else { if (punchT > .1f) { float to = punchAt && !punchAt.Dead ? Mathf.Atan2(punchAt.transform.position.x - transform.position.x, punchAt.transform.position.z - transform.position.z) * Mathf.Rad2Deg : G.rig.yaw; bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, to, 720 * dt); } transform.rotation = Quaternion.Euler(0, bodyYaw, 0); if (body.mover != null) { var lv = Quaternion.Euler(0, -bodyYaw, 0) * hv; body.Locomote(new Vector2(lv.x, lv.z)); } else if (punchT <= 0 || Speed > 1.2f) body.Locomote(Swimming ? Mathf.Min(1.1f, hv.magnitude) : grounded ? hv.magnitude : 0); }
        // prompts & interactions
        var near = shield ? null : NearestCar(1.7f); var store = Jobs.TakesE ? null : Shops.Nearby(transform.position, false);
        if (shield) G.hud.Prompt("<b>H</b> shove them away"); else if (near && !near.dead) G.hud.Prompt(near.display ? "" : near.net && near.net.Prompt != null ? near.net.Prompt : near.tracked ? "Press <b>F</b> to take the tank" : near.ai && near.driver && !near.driverDead ? "Press <b>F</b> to jack this vehicle" : "Press <b>F</b> to get in");
        else if (store != null) G.hud.Prompt($"Press <b>E</b> to enter {store.name}");
        else G.hud.Prompt(Aiming && Combat.Def(gun).oneHand && HumanShield.Near(this) ? "Press <b>H</b> to take them as a shield" : null);
        if (Down(Key.F) && near && !near.display && !near.dead) EnterCar(near);
        else if (Down(Key.E) && store != null) Shops.Open(store);
    }

    // ------------------------------------------------------------------ over a low wall, or up onto a ledge
    float climbT, climbLen, climbH, climbY, climbEnd, climbD; bool climbOver; Vector3 climbFrom, climbStart, climbN; public bool Climbing => climbT > 0;
    bool TryClimb(Vector3 dir)
    {
        if (body.mover == null || !body.Has("Vault") || !body.Has("ClimbUp")) return false; var o = transform.position; dir = Flat(dir).normalized; const int mask = Game.GroundMask; if (!Physics.SphereCast(o + Vector3.up * .5f - dir * .1f, .14f, dir, out var f, 1.05f, mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(f.normal.y) > .35f) return false; var n = -Flat(f.normal).normalized; if (Vector3.Dot(n, dir) < .6f) return false;
        var q = f.point + n * .14f; if (!Physics.Raycast(new Vector3(q.x, o.y + 1.85f, q.z), Vector3.down, out var top, 1.6f, mask, QueryTriggerInteraction.Ignore)) return false; float h = top.point.y - o.y; if (h < .52f || h > 1.38f || top.normal.y < .8f) return false; if (Physics.CheckCapsule(top.point + Vector3.up * .42f, top.point + Vector3.up * .9f, .22f, mask, QueryTriggerInteraction.Ignore)) return false;
        // thin, with ground behind it: over. Otherwise up, if there is room to stand
        var b = f.point + n * .80f; bool over = Physics.Raycast(new Vector3(b.x, top.point.y + .5f, b.z), Vector3.down, out var g, 3.4f, mask, QueryTriggerInteraction.Ignore) && g.point.y < top.point.y - .4f && g.point.y > o.y - 1.3f && !Physics.CheckCapsule(g.point + Vector3.up * .4f, g.point + Vector3.up * 1.5f, .27f, mask, QueryTriggerInteraction.Ignore) && !World.Lake(g.point);
        if (!over) { var u = f.point + n * .40f; if (!Physics.Raycast(new Vector3(u.x, o.y + 1.85f, u.z), Vector3.down, out g, 1.6f, mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(g.point.y - top.point.y) > .25f || Physics.CheckCapsule(g.point + Vector3.up * .4f, g.point + Vector3.up * 1.5f, .25f, mask, QueryTriggerInteraction.Ignore)) return false; h = g.point.y - o.y; }
        var clip = body.mover.lib.Find(over ? "Vault" : "ClimbUp"); climbOver = over; climbLen = clip.len; climbT = 1e-4f; climbH = h; climbY = o.y; climbEnd = g.point.y; climbN = n; climbStart = o; climbFrom = new Vector3(f.point.x, o.y, f.point.z) - n * .45f; climbD = clip.hips[clip.n - 1].z - clip.hips[0].z; cc.enabled = false; crouching = body.crouch = false; armed.aiming = false; queued = false; Aiming = false; body.Play(over ? "Vault" : "ClimbUp", .12f); Game.I.hud.Prompt(null); Sfx.At(Sfx.Step, o, .5f, .8f, 15); return true;
    }
    static float S(float x, float a, float b) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
    // the clip carries the hips over the wall; the same way is taken out of the clip and given to the player, so the camera moves along
    void Climb(float dt)
    {
        climbT += dt; float u = Mathf.Clamp01(climbT / climbLen), z = S(u, .06f, .96f), c = climbOver ? 0 : S(u, .18f, .90f), k = body.MotionScale, rise = climbOver ? (climbH - k) * (S(u, .10f, .32f) - S(u, .60f, .84f)) + (climbEnd - climbY) * S(u, .50f, .95f) : c * k + (climbH - k) * S(u, .10f, .34f); var p = Vector3.Lerp(climbStart, climbFrom, S(u, 0, .16f)) + climbN * (climbD * z * k) + Vector3.up * rise; transform.position = p; bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, Mathf.Atan2(climbN.x, climbN.z) * Mathf.Rad2Deg, 700 * dt); transform.rotation = Quaternion.Euler(0, bodyYaw, 0); body.mover.shift = new Vector3(0, -c, -climbD * z); armed.Show(false); Speed = 0; body.transform.localPosition = Vector3.zero;
        if (u < 1) return; climbT = 0; body.mover.shift = Vector3.zero; transform.position = new Vector3(p.x, climbEnd + .02f, p.z); vel = climbN * (Held(Key.W) ? 2.2f : .4f); cc.enabled = true; grounded = wasGround = true; body.Play("Idle", .18f); armed.Show(true);
    }
    void StopClimb() { if (climbT <= 0) return; climbT = 0; if (body.mover != null) body.mover.shift = Vector3.zero; if (!InCar && !rag) cc.enabled = true; }
    void OnControllerColliderHit(ControllerColliderHit h) { if (h.rigidbody && !h.rigidbody.isKinematic && h.rigidbody.mass < 90 && h.moveDirection.y > -.4f) h.rigidbody.AddForceAtPosition(h.moveDirection * Mathf.Clamp(Speed, 1, 6) * 7, h.point); else if (h.moveDirection.y > -.4f) Props.Push(h.collider, new Vector3(vel.x, 0, vel.z), h.point); }
    public Car NearestCar(float range)
    {
        Car best = null; float bd = range;
        foreach (var c in Car.all)
        {
            if (!c || !c.box || c.dead) continue; var p = transform.position + Vector3.up;
            if ((c.transform.position - p).sqrMagnitude > 100) continue;
            float d = Vector3.Distance(c.box.ClosestPoint(p), p); if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    void PushOutOfCars()
    {
        foreach (var c in Car.all)
        {
            if (!c || !c.box || c == car) continue;
            Vector3 p = transform.position; if ((c.transform.position - p).sqrMagnitude > 64) continue; if (CarTop.Standing(c, p)) continue;
            Vector3 l = c.transform.InverseTransformPoint(p + Vector3.up * .8f) - c.box.center;
            float hx = c.box.size.x / 2 + .32f, hz = c.box.size.z / 2 + .32f, hy = c.box.size.y / 2 + .8f;
            if (Mathf.Abs(l.x) < hx && Mathf.Abs(l.z) < hz && Mathf.Abs(l.y) < hy)
            {
                float spd = c.rb ? c.rb.linearVelocity.magnitude : 0; var cv = c.rb ? c.rb.linearVelocity : Vector3.zero;
                float px = hx - Mathf.Abs(l.x), pz = hz - Mathf.Abs(l.z);
                if (px < pz) l.x = Mathf.Sign(l.x) * hx; else l.z = Mathf.Sign(l.z) * hz;
                Vector3 w = c.transform.TransformPoint(l + c.box.center) - Vector3.up * .8f;
                cc.enabled = false; transform.position = new Vector3(w.x, p.y, w.z); cc.enabled = true;
                if (spd > 5.5f && !rag && Online.Struck(c)) { Game.I.PlayerHitByCar(c, spd); Collapse(cv * .8f + Vector3.up * (1.6f + spd * .16f), false); return; }
            }
        }
    }

    // ------------------------------------------------------------------ knocked down, dead, back on the feet
    public void Collapse(Vector3 v, bool dead)
    {
        if (InCar) return; StopClimb(); Boarding.Stop(body); if (rag) { dying |= dead; if (dead && rising) { rising = false; rag = Ragdoll.Go(body, v, Vector3.zero); } return; }
        crouching = body.crouch = false; body.transform.SetParent(null, true); cc.enabled = false; armed.aiming = false; queued = false; Aiming = false; rag = Ragdoll.Go(body, v, Random.insideUnitSphere * 2); dying = dead; rising = false; downT = 1.1f; Game.I.hud.Prompt(null); Speed = 0;
    }
    void DownUpdate(float dt)
    {
        downT -= dt; var c = rag.Center; float gy = Physics.Raycast(c + Vector3.up * .6f, Vector3.down, out var h, 30, Game.GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0;
        transform.position = rising ? body.transform.position : new Vector3(c.x, Mathf.Max(gy, c.y - .9f), c.z); Aiming = false;
        if (!dying && !rising && downT <= 0 && (rag.Settled || rag.Age > 6)) { rising = true; rag.GetUp(OnUp); }
    }
    void OnUp() { rag = null; rising = false; var p = body.transform.position; float y = body.transform.eulerAngles.y; Attach(); transform.position = p + Vector3.up * .03f; bodyYaw = y; transform.rotation = Quaternion.Euler(0, y, 0); vel = Vector3.zero; cc.enabled = true; }
    void Attach() { body.transform.SetParent(transform, false); body.transform.localPosition = Vector3.zero; body.transform.localRotation = Quaternion.identity; }
    public void Revive()
    {
        StopClimb(); Boarding.Stop(body); if (rag) { DestroyImmediate(rag); rag = null; } dying = rising = false; foreach (var d in body.GetComponentsInChildren<UnityEngine.Rendering.Universal.DecalProjector>()) d.gameObject.SetActive(false);
        body.anim.enabled = true; body.SetOffscreen(false); if (!InCar) Attach(); body.Play("Sit", 0); body.Play(InCar ? "Sit" : "Idle", 0); armed.Show(!InCar);
    }
    public void BlownOut(Car c) { if (car == c) ExitCar(true); Collapse(Vector3.up * 6.5f + Random.insideUnitSphere * 3, false); Game.I.Hurt(999); }

    // through the windshield (CrashOut): the body goes on at nearly the speed the car had
    bool quiet; public void ThrownOut(Car c, Vector3 v)
    {
        float off = c.seat ? (Passenger ? -c.seat.localPosition.x : c.seat.localPosition.x) : 0; quiet = true; ExitCar(true); quiet = false; if (rag) return; cc.enabled = false;
        var t = c.transform; var g = HumanBody.Find(t, "Glass_Windshield"); var gr = g ? g.GetComponent<Renderer>() : null; var at = gr ? t.InverseTransformPoint(gr.bounds.center) : new Vector3(0, 1.15f, .6f); at.x = off * .6f; at = t.TransformPoint(at) + t.up * .16f + t.forward * .1f;
        body.transform.rotation = Quaternion.Euler(0, t.eulerAngles.y, 0); var hips = body.Bone("hips"); if (hips) hips.rotation = Quaternion.AngleAxis(54, t.right) * hips.rotation; body.transform.position += at - (hips ? hips.position : body.transform.position); transform.position = at; float sp = v.magnitude;
        if (c.dmg) c.dmg.BreakWindshield(t.forward); Collapse(v * .8f + Vector3.up * (2.2f + sp * .05f), false); if (rag) Game.I.StartCoroutine(CrashOut.Clear(c, rag, sp + 4)); downT = 1.6f;
        Fx.Blood(at, t.forward, 1.3f, null); Sfx.At(Sfx.GlassBig, at, 1, Random.Range(.9f, 1.05f), 70); Sfx.At(Sfx.Flesh, at, .8f, .8f, 40); Game.I.rig.shake = Mathf.Max(Game.I.rig.shake, .9f); Game.I.hud.Toast("THROUGH THE WINDSHIELD", new Color(1, .6f, .45f)); Game.I.Hurt((sp - 12) * 1.25f);
    }
    // one hand is busy: only guns that need the other one
    public void FreeHand() { if (gun == Gun.Fists || Combat.Def(gun).oneHand && has[(int)gun]) return; for (int i = 1; i < Combat.COUNT; i++) if (has[i] && Combat.Def((Gun)i).oneHand && !Combat.Def((Gun)i).thrown) { Select((Gun)i); return; } Select(Gun.Fists); }

    public void EnterCar(Car c)
    {
        if (rag || c.dead || c.net && Online.Enter(c)) return; StopClimb(); if (c.ai && c.driver && !c.driverDead) { if (!c.owned) Game.I.Carjacked(c); } else if (c.police && !c.owned) Game.I.Carjacked(c);
        if (c.driver) { var d = c.driver; bool wasDead = c.driverDead; c.driver = null; c.driverDead = false; Game.I.EjectDriver(d, c, wasDead); }
        bool near = Boarding.Worth(c, transform.position); Boarding.Stop(body); var p0 = body.transform.position; var q0 = body.transform.rotation; if (!near) { Sfx.At(Sfx.DoorOpen, c.transform.position, .8f, 1, 40); if (!c.tracked) Sfx.At(Sfx.DoorClose, c.transform.position, .8f, Random.Range(.95f, 1.05f), 40, .55f); } if (!c.electric && !c.tracked && !c.ai) Sfx.At(Sfx.EngStart, c.transform.position, .55f, c.type == CarType.Truck ? .8f : 1, 40, near ? 1.5f : .5f);
        car = c; c.playerDriven = true; c.owned |= false; if (c.ai) { Destroy(c.ai); c.ai = null; }
        c.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; c.crew = 0;
        crouching = body.crouch = false; c.SetPlayerAudio(true); armed.aiming = false; armed.Show(false); queued = false; Aiming = false; c.SetDriver(body); body.SetShadows(true); body.SetVisible(!c.tracked); if (near) Boarding.In(body, c, c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f), p0, q0, false);
        cc.enabled = false; Game.I.hud.Prompt(null);
        if (c.police && c.siren) c.SetSiren(false);
    }

    public void ExitCar(bool force = false)
    {
        var c = car; if (!c) return; Boarding.Stop(body); bool rear = Passenger && body.transform.localPosition.z < -.6f + (c.seat ? c.seat.localPosition.z : 0); var sp = c.seat ? c.seat.localPosition : new Vector3(-.38f, .6f, -.3f); if (Passenger) sp = new Vector3(-sp.x, sp.y, sp.z - (rear ? .86f : 0)); var sp0 = body.transform.position; var sq0 = body.transform.rotation;
        Vector3 left = -c.transform.right; if (Passenger) left = -left; Vector3[] tries = { c.transform.position + left * (c.halfWidth + .9f), c.transform.position - left * (c.halfWidth + .9f), c.transform.position - c.transform.forward * (c.halfLength + .9f), c.transform.position + Vector3.up * 2.2f };
        Vector3 spot = tries[3]; int way = 3;
        for (int k = 0; k < tries.Length; k++)
        {
            var t = tries[k];
            Vector3 q = new Vector3(t.x, Mathf.Max(t.y, World.GroundH(t.x, t.z)) + .05f, t.z); if (k < 3 && Physics.Raycast(q + Vector3.up * .9f, Vector3.down, out var gh, 2.2f, Game.GroundMask, QueryTriggerInteraction.Ignore)) q.y = gh.point.y + .05f;
            if (!Physics.CheckCapsule(q + Vector3.up * .4f, q + Vector3.up * 1.5f, .3f, Game.GroundMask | (1 << Game.LCar), QueryTriggerInteraction.Ignore)) { spot = q; way = k; break; }
        }
        bool near = !force && way == 0 && Boarding.Worth(c, spot); if (!near && !quiet) { Sfx.At(Sfx.DoorOpen, c.transform.position, .7f, 1, 40); Sfx.At(Sfx.DoorClose, c.transform.position, .8f, Random.Range(.95f, 1.05f), 40, .7f); }
        if (!Passenger) { c.playerDriven = false; c.throttle = 0; c.steer = 0; c.handbrake = true; c.SetPlayerAudio(false); c.driver = null; } Passenger = false;
        if (!c.tracked) c.rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
        body.SetVisible(true); Attach(); transform.position = spot; transform.rotation = Quaternion.Euler(0, c.transform.eulerAngles.y, 0); bodyYaw = c.transform.eulerAngles.y; if (near) Boarding.Out(body, c, sp, sp0, sq0, rear); else body.Play("Idle", .1f); armed.Show(!near);
        vel = Vector3.zero; car = null; cc.enabled = true; wasGround = grounded = true; airT = 0; body.Air(true, 0);
    }

    public void Teleport(Vector3 pos, float yaw)
    {
        StopClimb(); if (rag) Revive(); if (InCar) ExitCar(true); Boarding.Stop(body); body.Moved(); IslandTiles.Ready(pos, 160);
        cc.enabled = false; transform.position = pos; bodyYaw = yaw; transform.rotation = Quaternion.Euler(0, yaw, 0); vel = Vector3.zero; cc.enabled = true;
    }
}
