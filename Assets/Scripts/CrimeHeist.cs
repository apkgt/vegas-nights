using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// Masks on, guns out: shops, gas stations, jewellers, casino cages. They come with a car if there is a kerb for it, one stays at the wheel.
public class StoreJob2 : CrimeScene
{
    readonly RobKind first; CrimeMan clerk, driver; readonly List<CrimeMan> inside = new List<CrimeMan>(); public override string What => place != null && place.kind == RobKind.Casino ? "casino robbery" : place != null && place.kind == RobKind.Jeweller ? "jewel robbery" : place != null && place.kind == RobKind.Gas ? "gas station robbery" : "store robbery";
    public StoreJob2(RobKind k) { first = k; }
    protected virtual bool Suits(RobPlace p) => first == RobKind.Mart ? p.kind == RobKind.Mart || p.kind == RobKind.Gas || p.kind == RobKind.Clothes || p.kind == RobKind.Guns || p.kind == RobKind.Paint || p.kind == RobKind.Dealer : p.kind == first;
    protected virtual int Crew(RobPlace p) => p.kind == RobKind.Casino ? 3 : p.kind == RobKind.Jeweller ? 3 : Random.Range(1, 3);
    public override bool Prepare()
    {
        RobPlace best = null; float bs = 1e9f; foreach (var p in Robbery.places) { if (!Suits(p) || p.Closed || p.tape || Crime.Busy(p) || Robbery.job != null && Robbery.job.place == p) continue; float d = D2(p.door, G.PlayerPos); if (d < (forced ? 10 : 48) || d > (forced ? 900 : 230)) continue; float s = Mathf.Abs(d - 80) + Random.value * 60; if (s < bs) { bs = s; best = p; } } if (best == null) return false; place = best; pos = best.door; where = best.name; int n = Crew(best); Vector3 at; getaway = ParkedCar(pos + best.Out * 9, Random.value < .6f ? CarType.Sedan : CarType.Suv, new Color(Random.value * .2f, Random.value * .2f, Random.value * .25f), 4, 70, true); if (!getaway && Random.value < .4f && !forced) return false;
        if (getaway) at = Services.DoorSpot(getaway, 1); else if (!Hide(pos, 12, 45, out at)) return false;
        for (int i = 0; i < n; i++) { var q = getaway ? getaway.transform.position + getaway.transform.right * (getaway.halfWidth + .8f + (i / 2) * .8f) + getaway.transform.forward * (.6f - i % 2 * 1.5f) : at + new Vector3(i * .9f, 0, i * .5f); var m = CrimeMan.Make(this, CrimeMan.Side.Crook, q, getaway ? getaway.transform.eulerAngles.y + 90 : 0, i == 0 && Random.value < .4f ? Gun.Shotgun : Random.value < .25f ? Gun.Smg : Gun.Pistol, Random.value < .12f); if (!m) return false; m.boss = i == 0; m.nerve = Random.Range(.3f, .95f); m.p.armed?.Show(false); inside.Add(m); }
        if (getaway && (n > 1 || Random.value < .6f)) { driver = CrimeMan.Make(this, CrimeMan.Side.Crook, Services.DoorSpot(getaway, 0), getaway.transform.eulerAngles.y - 90, Gun.Pistol); if (driver) { driver.p.armed?.Show(false); driver.Sit(getaway, 0); } } if (getaway && getaway.ai) getaway.ai.parked = true; return true;
    }
    // where they stand inside: in front of the counter, at the door, in the middle
    protected Vector3 Spot(int i) { var s = place.spot; var r = Vector3.Cross(Vector3.up, place.Out); if (place.room == null || !place.room.WalkIn) return place.spot + place.Out * (.3f + i * .5f) + r * (i == 0 ? 0 : i % 2 == 0 ? 1.3f : -1.3f); return i == 0 ? s : i == 1 ? place.room.P("door") - place.Out * 1.5f + r * .8f : Vector3.Lerp(s, place.room.P("door"), .5f) + r * (i % 2 == 0 ? 1.1f : -1.1f); }
    protected void Clerk()
    {
        RobActor a = null; foreach (var x in place.people) if (x && x.Here && (x.role == RobActor.Role.Clerk || x.role == RobActor.Role.Teller)) { a = x; break; } if (a) { foreach (var x in place.people) if (x && x.Here) { if (x.role == RobActor.Role.Customer) x.Set(Random.value < .7f ? RobActor.Mood.Cower : RobActor.Mood.Flee); else if (x.role == RobActor.Role.Guard) x.Set(RobActor.Mood.Hands); else x.Set(RobActor.Mood.Hands); } a.Speak(CrimeLines.Pick(CrimeLines.CLERK)); act = a; return; }
        if (place.kind == RobKind.Atm || Crime.Men > Crime.MAXMEN) return; clerk = CrimeMan.Make(this, CrimeMan.Side.Folk, place.clerkPos, place.clerkYaw, Gun.Fists, Random.value < .45f); if (!clerk) return; RobActor.Dress(clerk.body, place.kind, false); clerk.p.transform.position = place.clerkPos;
    }
    RobActor act;
    protected override IEnumerator Script()
    {
        var a = inside[0]; foreach (var m in inside) m.Go(Spot(inside.IndexOf(m)), 1.7f, .7f); float far = D2(a.Pos, place.door); yield return Until(() => !a || !a.Able || D2(a.Pos, place.door) < Mathf.Min(7, far * .6f), 60); if (!a || !a.Able) yield break; foreach (var m in inside) { m.Mask(place.kind == RobKind.Casino ? 2 : Random.value < .7f ? 0 : 1); m.p.armed?.Show(true); m.speed = 3.4f; } yield return Wait(.6f);
        foreach (var m in inside) if (m.Able) m.Go(Spot(inside.IndexOf(m)), 3.6f, .7f); yield return Until(() => !a || !a.Able || a.There || D2(a.Pos, Spot(0)) < 1.3f, 14); if (!a || !a.Able) yield break; if (!act && !clerk) Clerk(); pos = a.Pos; Hot(16); a.Say(CrimeLines.HOLDUP); if (place.people.Count > 0 || D2(G.PlayerPos, pos) < 20) playerSaw = true; var tgt = act ? act.transform : clerk ? clerk.transform : null; if (tgt) a.Aim(tgt); else a.Aim(place.till); for (int i = 1; i < inside.Count; i++) if (inside[i].Able) { var m = inside[i]; m.Aim(place.door + place.Out * 4); }
        if (clerk) { clerk.look = a.transform; clerk.Set(CrimeMan.Act.Hands); clerk.Say(CrimeLines.CLERK); } yield return Wait(2.2f); if (act && act.Here) act.Set(RobActor.Mood.Fill); var rule = Robbery.Rules(place.kind); float fill = Mathf.Min(rule.fill, 16) * Random.Range(.8f, 1.1f), say = 3, alarm = Random.value < .75f || forced ? Random.Range(2f, 7f) : 99; for (float e = 0; e < fill; e += Time.deltaTime)
        {
            if (!a.Able) { foreach (var m in inside) if (m.Able) { a = m; a.Go(Spot(0), 3, .8f); break; } if (!a.Able) yield break; } if (clerk && clerk.Able && e > 1 && clerk.act == CrimeMan.Act.Hands) { clerk.Set(CrimeMan.Act.Work); clerk.lookAt = place.till; clerk.look = null; clerk.Put(BodyPose.P.Give, fill); } alarm -= Time.deltaTime; if (alarm <= 0 && alarm > -5) { alarm = -9; if (!place.alarmed) Sfx.At(Sfx.Chime, pos, .6f, .5f, 60); place.alarmed = true; Report("ALARM AT " + place.name.ToUpper(), place.kind == RobKind.Casino || place.kind == RobKind.Jeweller ? 3 : 2); } say -= Time.deltaTime; if (say <= 0) { say = Random.Range(4f, 7f); a.Say(CrimeLines.FASTER); } Crowd(); yield return null;
        }
        taken = Robbery.Amount(place); int carriers = Mathf.Max(1, inside.Count - 1), k = 0; foreach (var m in inside) if (m.Able && k++ < carriers) m.Carry(taken / carriers); place.tillEmpty = true; place.cooldown = Mathf.Max(place.cooldown, 240); a.Say(CrimeLines.GOGO); yield return Wait(.6f); if (!reported && reportT < 0) Report("ROBBERY AT " + place.name.ToUpper(), 2); Escape();
    }
    protected virtual void Crowd() { }
    protected override void OnEscape() { base.OnEscape(); if (act && act.Here) act.Set(RobActor.Mood.Cower); if (clerk && clerk.Able) { var c = clerk; c.Set(CrimeMan.Act.Cower); Crime.Later(9, () => { if (c && c.Able) c.Set(CrimeMan.Act.Phone); }); } foreach (var m in inside) if (m.Able && !getaway) m.Set(CrimeMan.Act.Flee); }
}

// The big one: four in masks and one at the wheel, people on the floor, bags, and the police outside before they are done.
public class BankHeist : StoreJob2
{
    float clock, demandT; bool swat, heli, talked; CrimeMan hostage; Helicopter bird; public override string What => "bank robbery";
    public BankHeist() : base(RobKind.Bank) { }
    protected override bool Suits(RobPlace p) => p.kind == RobKind.Bank; protected override int Crew(RobPlace p) => 4;
    // with people on the floor they do not run at the first siren
    protected override bool HoldOut(CrimeMan m) { if (hotT < 26 && m.nerve > .25f) { if (!talked) { talked = true; m.Say(CrimeLines.HOSTAGE); } return true; } return false; }
    protected override void Crowd()
    {
        clock += Time.deltaTime; if (!reported && clock > 4) Report("SILENT ALARM AT " + place.name.ToUpper(), 3); if (reported && clock > 14 && !swat && units.Count > 0 && Crime.Units < Crime.MAXCARS) { swat = true; var u = CrimeCar.Send(this, true); if (u != null) units.Add(u); } if (!heli && clock > 10 && reported) { heli = true; CrimeHeli.Over(this); }
        foreach (var f in folk) if (f && f.Able && f.act == CrimeMan.Act.Stand && f.side == CrimeMan.Side.Folk) f.Set(CrimeMan.Act.Cower);
    }
    public override bool Prepare() { if (!base.Prepare()) return false; foreach (var m in gang) { m.nerve = Mathf.Max(m.nerve, .5f); m.p.hp = m.hp0 = 130; if (Random.value < .5f) m.Draw(Random.value < .5f ? Gun.Rifle : Gun.Smg); m.p.armed?.Show(false); } want = 3; return true; }
    protected override IEnumerator Script() { yield return base.Script(); }
    protected override void OnEscape() { base.OnEscape(); if (!heli) { heli = true; CrimeHeli.Over(this); } if (!swat && Crime.Units < Crime.MAXCARS && reported) { swat = true; var u = CrimeCar.Send(this, true); if (u != null) units.Add(u); } }
}

// The police helicopter over a big one: circles with its light on the place and leaves when it is over.
public class CrimeHeli : MonoBehaviour
{
    CrimeScene s; float t, a, yaw; AudioSource snd; Transform rotor, tail; Quaternion r0, t0; Light lamp; Vector3 vel;
    public static void Over(CrimeScene s)
    {
        if (s == null || Helicopter.all.Count > 1) return; var hc = Helicopter.Spawn(false, s.pos); if (!hc) return; var go = hc.gameObject; Helicopter.all.Remove(hc); Object.DestroyImmediate(hc); foreach (var x in go.GetComponentsInChildren<Light>(true)) x.enabled = false; foreach (var x in go.GetComponentsInChildren<AudioSource>()) x.Stop(); var h = go.AddComponent<CrimeHeli>(); h.s = s; h.a = Random.value * 6.28f; h.snd = Sfx.Loop(go, Sfx.Rotor, .9f, 420); h.rotor = HumanBody.Find(go.transform, "MainRotor"); h.tail = HumanBody.Find(go.transform, "TailRotor"); if (h.rotor) h.r0 = h.rotor.localRotation; if (h.tail) h.t0 = h.tail.localRotation; var l = new GameObject("lamp"); l.transform.SetParent(go.transform, false); l.transform.localPosition = new Vector3(0, -.9f, 1.4f); h.lamp = l.AddComponent<Light>(); h.lamp.type = LightType.Spot; h.lamp.range = 120; h.lamp.spotAngle = 13; h.lamp.intensity = 0; h.lamp.color = new Color(.9f, .95f, 1); h.lamp.shadows = LightShadows.None;
    }
    void Update()
    {
        float dt = Time.deltaTime; t += dt; bool over = s == null || s.done || s.phase == CrimeScene.Phase.Over || t > 170; var c = over ? transform.position + transform.forward * 200 + Vector3.up * 60 : s.Point; a += dt * .16f; var want = over ? c : c + new Vector3(Mathf.Cos(a) * 42, 38 + Mathf.Sin(t * .4f) * 2, Mathf.Sin(a) * 42); float top = Physics.Raycast(new Vector3(transform.position.x, 400, transform.position.z), Vector3.down, out var hit, 500, Game.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point.y : 0; want.y = Mathf.Max(want.y, top + 15);
        var wv = Vector3.ClampMagnitude((want - transform.position) * .5f, over ? 38 : 30); vel = Vector3.Lerp(vel, wv, 1 - Mathf.Exp(-dt * 1.3f)); transform.position += vel * dt; var look = over ? vel : c - transform.position; look.y = 0; if (look.sqrMagnitude > 1) yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, dt * 50); transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(Mathf.Clamp(Vector3.Dot(vel, Quaternion.Euler(0, yaw, 0) * Vector3.forward) * .5f, -12, 14), yaw, Mathf.Clamp(-Vector3.Dot(vel, Quaternion.Euler(0, yaw, 0) * Vector3.right) * .8f, -16, 16)), 1 - Mathf.Exp(-dt * 3)); if (rotor) rotor.localRotation = r0 * Quaternion.Euler(0, t * 1500, 0); if (tail) tail.localRotation = t0 * Quaternion.Euler(t * 1800, 0, 0);
        var G = Game.I; lamp.intensity = over ? 0 : 5200 * Mathf.Clamp01(G.night * 1.4f); if (!over) lamp.transform.rotation = Quaternion.LookRotation(c - lamp.transform.position); if (over && CrimeScene.D2(transform.position, G.PlayerPos) > 320 || t > 220) Destroy(gameObject);
    }
}
