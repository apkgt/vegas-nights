using System.Collections.Generic;
using UnityEngine;

// A car everybody can see. Whoever drives it (or drove it last) owns it: their computer does the real physics and sends where it is;
// everywhere else (remote) it is steered along that path with velocities, so it still pushes and is pushed, and the wheels turn with it.
public class NetCar : MonoBehaviour
{
    public uint id; public Car car; public int owner, driver = Wire.NOBODY; public bool remote, lit, npc, traffic; public double takeAt = -9, born, usedAt; public bool deadSent; public RideMsg now; public Color paint; public float hp = 100;
    readonly NetTrack<RideMsg> track = new NetTrack<RideMsg>(); bool placed; float gap, honkT, burnT, soundV, skidV; AudioSource engine, skid, horn; HumanBody chauffeur; public float Off { get; private set; } public float Gap => gap;
    static Game G => Game.I; public bool Mine => !remote; public bool Dead => !car || car.dead;

    public static NetCar Share(Car c, uint id, int owner) { var k = c.net; if (!k) k = c.gameObject.AddComponent<NetCar>(); k.car = c; c.net = k; k.id = id; k.owner = owner; k.paint = c.paint; k.hp = c.health; k.born = k.usedAt = Wire.Now; return k; }
    // somebody else's car turns up in this world
    public static NetCar Make(NetCarInfo i)
    {
        Clear(i.p); var c = Car.Spawn((CarType)i.type, i.p, i.q.eulerAngles.y, i.paint, (i.flags & NetCarInfo.POLICE) != 0); c.transform.SetPositionAndRotation(i.p, i.q); c.rb.position = i.p; c.rb.rotation = i.q; var k = Share(c, i.id, i.owner); k.driver = i.driver; k.traffic = (i.flags & NetCarInfo.TRAFFIC) != 0; k.npc = k.traffic && (i.flags & NetCarInfo.NPC) != 0; k.now = new RideMsg { id = i.id, p = i.p, q = i.q, hp = 100 }; k.SetRemote(true); return k;
    }
    // our own parked and passing cars make room for one that really is there
    static void Clear(Vector3 p)
    {
        foreach (var o in Car.all.ToArray())
        {
            if (!o || o.net || o.display || o == G.player.car || (o.transform.position - p).sqrMagnitude > 4.6f * 4.6f) continue; bool plain = !o.owned && !o.rare && o != G.HeroCar && !o.police && !o.Emergency && (!o.ai || o.ai.mode == CarAI.Mode.Traffic); if (plain) { Car.all.Remove(o); Destroy(o.gameObject); continue; }
            var t = o.transform; for (int k = 1; k < 9; k++) { var q = t.position - t.forward * (6.5f * k) + Vector3.up * .25f; if (Physics.CheckBox(q + Vector3.up * .9f, new Vector3(1, .6f, 2.4f), t.rotation, Game.GroundMask | 1 << Game.LCar | 1 << Game.LProp, QueryTriggerInteraction.Ignore)) continue; t.position = q; o.rb.position = q; o.rb.linearVelocity = Vector3.zero; break; }
        }
    }
    public void SetRemote(bool on)
    {
        bool was = remote; remote = on; var rb = car.rb; rb.useGravity = !on && !car.Sinking; rb.maxAngularVelocity = on ? 25 : 9; track.Clear(); if (on) { placed = false; if (car.ai) { Destroy(car.ai); car.ai = null; } car.handbrake = false; car.brakeHold = false; car.NetDouse(); if (car.playerDriven) car.SetPlayerAudio(false); now.p = rb.position; now.q = rb.rotation; now.v = now.w = Vector3.zero; now.hp = Mathf.Max(0, car.health); }
        else { lit = false; NoChauffeur(); Quiet(); if (was) { car.NetWheels(0, Vector3.Dot(rb.linearVelocity, transform.forward), 0, true, 0); car.throttle = car.steer = 0; car.handbrake = true; car.brakeHold = false; if (car.thr) car.thr.boost = car.thr.lift = false; car.health = Mathf.Max(car.health, 3); if (now.Is(NetBit.BURN)) car.Damage(car.hull * .05f, false); } usedAt = Wire.Now; }
    }
    // somebody else's traffic car, stolen here: the physics are ours from now on, and the one at the wheel is a real driver who can be thrown out
    public void Hijack() { var d = chauffeur; chauffeur = null; owner = Online.Me; takeAt = Wire.Now; SetRemote(false); if (d && car) { car.SetDriver(d); car.driverDead = false; } }
    public void Handover(int to, int drv) { if (owner != to) track.Clear(); owner = to; driver = drv; }
    public void Take(RideMsg r) { if (!remote || !track.Add(r.t, r)) return; driver = r.Is(NetBit.DRIVER) ? owner : Wire.NOBODY; npc = r.Is(NetBit.NPC); usedAt = Wire.Now; }
    bool Sample(float dt)
    {
        if (!track.Look(Online.Clock(owner), Wire.Now, dt, Online.DELAY, out var a, out var b, out float f, out float h, out float over)) return false; gap = Mathf.Max(0, over);
        if (h <= 0) { now = a; if (over > 0) { float k = Mathf.Min(over, .25f), wm = a.w.magnitude; now.p = a.p + a.v * k; if (wm > .01f) now.q = Quaternion.AngleAxis(wm * Mathf.Rad2Deg * k, a.w / wm) * a.q; if (over > .25f) now.v = now.w = Vector3.zero; } return true; }
        now = f < .5f ? a : b; if (NetTrack<RideMsg>.Jumped(a.p, a.v, b.p, b.v, h, 8)) { now.p = f < .999f ? a.p : b.p; now.q = f < .999f ? a.q : b.q; return true; }
        now.p = h < .4f ? NetTrack<RideMsg>.Curve(a.p, a.v, b.p, b.v, h, f) : Vector3.Lerp(a.p, b.p, f); now.q = Quaternion.Slerp(a.q, b.q, f); now.v = Vector3.Lerp(a.v, b.v, f); now.w = Vector3.Lerp(a.w, b.w, f); now.steer = Mathf.Lerp(a.steer, b.steer, f); now.rpm = Mathf.Lerp(a.rpm, b.rpm, f); now.gunYaw = Mathf.LerpAngle(a.gunYaw, b.gunYaw, f); now.gunPitch = Mathf.Lerp(a.gunPitch, b.gunPitch, f); return true;
    }
    void FixedUpdate()
    {
        if (!remote || !car || car.dead || car.Sinking || car.rb.isKinematic) return; float dt = Time.fixedDeltaTime; if (!Sample(dt)) return; var rb = car.rb; var err = now.p - rb.position; Off = err.magnitude;
        if (!placed || Off > 7 || Quaternion.Angle(now.q, rb.rotation) > 120) { placed = true; transform.SetPositionAndRotation(now.p, now.q); rb.position = now.p; rb.rotation = now.q; rb.linearVelocity = now.v; rb.angularVelocity = now.w; return; }
        bool still = now.v.sqrMagnitude < .0025f && now.w.sqrMagnitude < .0025f && Off < .012f; if (still && rb.linearVelocity.sqrMagnitude < .01f) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; return; }
        rb.linearVelocity = now.v + Vector3.ClampMagnitude(err * 11, 30); var dq = now.q * Quaternion.Inverse(rb.rotation); dq.ToAngleAxis(out float ang, out var ax); if (ang > 180) ang -= 360; rb.angularVelocity = now.w + (Mathf.Abs(ang) > .02f && Wire.Finite(ax) ? Vector3.ClampMagnitude(ax * (ang * Mathf.Deg2Rad * 11), 14) : Vector3.zero);
    }
    void Update()
    {
        if (!car) return; if (car.Sinking || car.dead) { if (remote) { Quiet(); lit = false; if (car.Sinking) Empty(); } return; } if (!remote) return; float dt = Time.deltaTime; bool live = now.Is(NetBit.DRIVER) || now.Is(NetBit.NPC);
        car.steer = now.steer; car.throttle = live ? now.throttle : 0; car.handbrake = now.Is(NetBit.HAND); car.brakeHold = now.Is(NetBit.BRAKE); car.rpm01 = now.rpm; car.slip = now.slip; if (track.Count > 0) car.health = Mathf.Max(.5f, now.hp); lit = live; hp = now.hp; bool siren = now.Is(NetBit.SIREN); if (car.siren != siren) car.SetSiren(siren); float v = Vector3.Dot(car.rb.linearVelocity, transform.forward);
        car.NetWheels(now.steer, v, Mathf.Clamp01((now.slip / 3.2f - .35f) * .45f), now.Is(NetBit.AIRBORNE), dt); if (car.thr) { car.thr.boost = now.Is(NetBit.BOOST); car.thr.lift = now.Is(NetBit.LIFT); }
        if (car.tracked && live) { float y = now.gunYaw * Mathf.Deg2Rad, p = now.gunPitch * Mathf.Deg2Rad, c = Mathf.Cos(p); car.AimGun((car.turret ? car.turret.position : transform.position + Vector3.up * 2) + new Vector3(Mathf.Sin(y) * c, Mathf.Sin(p), Mathf.Cos(y) * c) * 60, dt, 70); }
        if (now.Is(NetBit.BURN)) { burnT -= dt; if (burnT <= 0) { burnT = .08f; Fx.Fire(car.EnginePos + Random.insideUnitSphere * .4f, Vector3.up * .8f + car.rb.linearVelocity * .6f, .8f); } }
        if (npc && live && !chauffeur && !car.tracked) { chauffeur = HumanBody.Create(!car.police && Random.value < .4f, car.police ? Outfit.Cop() : Outfit.Random(), transform.position, 0); car.SetDriver(chauffeur); } else if ((!npc || !live) && chauffeur) NoChauffeur(); Sound(dt, live, v);
    }
    void NoChauffeur() { if (!chauffeur) return; if (car && car.driver == chauffeur) car.driver = null; Destroy(chauffeur.gameObject); chauffeur = null; }

    // ------------------------------------------------------------------ what you hear of it
    void Sound(float dt, bool live, float v)
    {
        float d2 = (G.cam.transform.position - transform.position).sqrMagnitude; bool near = live && d2 < 110 * 110 && G.player.car != car || live && G.player.car == car; if (near && !engine)
        {
            var clip = car.electric ? Sfx.Ev : car.type == CarType.Tank ? Sfx.TankLoop : car.type == CarType.Truck || car.Emergency ? Sfx.TruckLoop : car.type == CarType.Sport ? Sfx.EngMid : Sfx.EngLow; engine = Sfx.Loop(gameObject, clip, 0, 110); engine.minDistance = 3; engine.dopplerLevel = .7f; skid = Sfx.Loop(gameObject, Sfx.Skid, 0, 90); skid.dopplerLevel = 0; if (clip) engine.time = Random.value * clip.length * .8f;
        }
        if (!engine) return; bool big = car.type == CarType.Tank || car.type == CarType.Truck || car.Emergency; float sp = Mathf.Abs(v), want = near ? (big ? .45f : .20f) + .45f * now.rpm + .12f * Mathf.Abs(now.throttle) : 0; soundV = Mathf.MoveTowards(soundV, want, dt * 1.8f); engine.volume = soundV; engine.pitch = Mathf.Lerp(engine.pitch, car.electric ? .42f + 1.5f * now.rpm : big ? .8f + now.rpm * .5f + sp * .008f : .72f + now.rpm * .95f + sp * .005f, 1 - Mathf.Exp(-dt * 9));
        skidV = Mathf.MoveTowards(skidV, near && !now.Is(NetBit.AIRBORNE) ? Mathf.Clamp01((now.slip - 1.6f) / 6f) * .5f : 0, dt * 3); skid.volume = skidV; skid.pitch = .86f + Mathf.Clamp(sp, 0, 45) * .006f; if (soundV <= 0 && !near) Quiet();
        bool honk = near && now.Is(NetBit.HORN); if (honk && !horn) { horn = Sfx.Loop(gameObject, Sfx.Horn, .7f, 120); horn.dopplerLevel = .6f; } else if (!honk && horn) { Destroy(horn); horn = null; }
    }
    void Quiet() { if (engine) Destroy(engine); if (skid) Destroy(skid); if (horn) Destroy(horn); engine = skid = horn = null; soundV = skidV = 0; }

    // ------------------------------------------------------------------ what we send about a car of ours
    public RideMsg Capture()
    {
        var rb = car.rb; var p = G.player; bool me = p.Driving && p.car == car, chauffeured = !me && car.ai && car.driver && !car.driverDead; ushort f = 0; if (car.handbrake) f |= NetBit.HAND; if (car.brakeHold) f |= NetBit.BRAKE; if (car.siren) f |= NetBit.SIREN; if (car.burning) f |= NetBit.BURN; if (me) f |= NetBit.DRIVER; if (chauffeured) f |= NetBit.NPC; if (!car.AnyWheel) f |= NetBit.AIRBORNE; if (car.Sinking) f |= NetBit.SINK;
        if (me && car.thr) { if (car.thr.boost && car.thr.psi > 0) f |= NetBit.BOOST; if (car.thr.lift && car.thr.psi > 0) f |= NetBit.LIFT; } if (me && !G.paused && !G.menu && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.hKey.isPressed) f |= NetBit.HORN;
        var r = new RideMsg { id = id, t = Wire.Ms, flags = f, p = rb.position, q = rb.rotation, v = rb.linearVelocity, w = rb.angularVelocity, steer = car.steer, throttle = car.throttle, rpm = car.rpm01, hp = car.health, slip = car.slip }; if (car.tracked) { var d = car.GunDir; r.gunYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; r.gunPitch = Mathf.Asin(Mathf.Clamp(d.y, -1, 1)) * Mathf.Rad2Deg; } driver = me ? Online.Me : Wire.NOBODY; now = r; return r;
    }
    float sendAt; Vector3 sentP; public bool Due(float t) { float v = car.rb.linearVelocity.magnitude; bool busy = G.player.car == car || v > .25f || car.rb.angularVelocity.magnitude > .2f || (car.rb.position - sentP).sqrMagnitude > .01f; if (t < sendAt) return false; sendAt = t + (busy ? (car.ai && G.player.car != car ? .1f : .05f) : 1.4f); sentP = car.rb.position; return true; }

    // ------------------------------------------------------------------ hurt
    // a round of ours in somebody else's car: holes and glass here, the rest is up to its owner
    public void Bullet(float dmg, Vector3 at, bool byPlayer)
    {
        if (!car || car.dead) return; if (byPlayer && !Online.CanHurtCar(this)) return; car.dmg.BulletAt(at, (transform.position + Vector3.up * .7f - at).normalized); if (!byPlayer) return; Online.net.SendCarHit(new CarHitMsg { car = id, gun = (byte)G.player.gun, dmg = dmg, at = Vector3.ClampMagnitude(transform.InverseTransformPoint(at), 12) }); G.OnCarShot(car);
    }
    public void Dent(DentMsg d) { if (!car || car.dead || !remote) return; var p = transform.TransformPoint(Vector3.ClampMagnitude(d.at, 9)); var dir = transform.TransformDirection(d.dir); car.dmg.Hit(p, dir, d.speed, .8f, d.span); if (d.speed > 6) { Fx.Scrape(p, -dir, d.speed); Sfx.At(d.speed > 13 ? Sfx.CrashBig : Sfx.Crash, p, Mathf.Clamp01(.25f + d.speed / 24f), Random.Range(.9f, 1.1f), 60 + d.speed * 6); } }
    // may: whether it may hurt us
    public void Explode(bool may)
    {
        if (!car || car.dead) return; deadSent = true; bool inside = G.player.car == car && G.player.Passenger; foreach (var b in Online.bodies) if (b && b.Ride == this) b.GetOut(true); if (inside) G.player.EndRide(); NoChauffeur(); Quiet(); remote = false; car.rb.useGravity = true; car.rb.maxAngularVelocity = 9; car.health = 0;
        bool busy = G.busy, keep = Online.Shield; if (!may) { G.busy = true; Online.Shield = true; } try { car.Explode(); } finally { if (!may) { G.busy = busy; Online.Shield = keep; } }
        if (inside) { G.player.Collapse(Vector3.up * 6.5f + Random.insideUnitSphere * 3, false); if (may) G.Hurt(999); }
    }
    public void Mend(Color c, bool repair) { if (!car || car.dead) return; car.SetPaint(c); paint = c; if (repair) { car.Repair(); now.hp = 100; } }
    // everybody out (the car is about to go)
    public void Empty() { foreach (var b in Online.bodies) if (b && b.Ride == this) b.GetOut(true); if (G.player && G.player.car == car) { if (G.player.Passenger) G.player.EndRide(); else G.player.ExitCar(true); } NoChauffeur(); }
    public int FreeSeat() { if (!car || car.tracked) return -1; int last = car.Low ? 1 : 3; for (int s = 1; s <= last; s++) { bool taken = G.player.car == car && Online.MySeat == s; foreach (var b in Online.bodies) if (b && b.now.car == id && b.now.seat == s) taken = true; if (!taken) return s; } return -1; }
    // the line at the door; null: the usual one
    public string Prompt { get { if (!Online.On || Dead || !remote) return null; int d = Online.DriverOf(this); if (d == Wire.NOBODY && !npc) return null; return FreeSeat() < 0 ? "" : d == Wire.NOBODY ? "Press <b>F</b> to get in the back" : $"Press <b>F</b> to ride with {Online.net.NameOf(d)}"; } }
    void OnDestroy() { if (car && car.net == this) car.net = null; Online.Lost(this); }
}
