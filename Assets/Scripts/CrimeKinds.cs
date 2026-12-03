using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// What happens in the streets: cars are stolen, people are mugged, gangs shoot it out. Every script starts out of sight.
public abstract class StreetCrime : CrimeScene
{
    protected static float Yaw(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
    // a stranger on the sidewalk, some way off, who is alone enough
    protected static Ped Stranger(float r0, float r1) { var l = new List<Ped>(); foreach (var q in Ped.all) { if (!q || !q.Free || q.Buddy || q.who != null && (q.who.Close || q.who.story) || CrimeMan.Of(q) || Room.At(q.transform.position) != null) continue; float d = D2(q.transform.position, G.PlayerPos); if (d < r0 || d > r1 || Mathf.Abs(q.transform.position.y - G.PlayerPos.y) > 5) continue; l.Add(q); } return l.Count == 0 ? null : l[Random.Range(0, l.Count)]; }
    // everybody looks over both shoulders
    protected IEnumerator LookRound(CrimeMan m, float s) { float y = m ? m.transform.eulerAngles.y : 0; for (float e = 0; e < s && m && m.Able; e += Time.deltaTime) { m.Stand(m.Pos + Quaternion.Euler(0, y + Mathf.Sin(e * 2.1f) * 85, 0) * Vector3.forward * 4 + Vector3.up * 1.5f); yield return null; } }
    // strikes a window in: glass, and the alarm goes
    protected static void Window(Car c, float side) { var p = c.transform.TransformPoint(new Vector3(side * c.halfWidth, .95f, .2f)); var b = new Bounds(p, new Vector3(.1f, .45f, .8f)); Fx.Glass(b, c.transform.right * -side, c.transform.right * -side); Sfx.At(Sfx.GlassBreak, p, 1, Random.Range(.95f, 1.05f), 60); }
}

// The alarm of a car: horn and lights for a while.
public class CrimeAlarm : MonoBehaviour
{
    Car c; float t, next; Light l; public static void On(Car c, float s) { var a = c.GetComponent<CrimeAlarm>(); if (!a) a = c.gameObject.AddComponent<CrimeAlarm>(); a.c = c; a.t = s; }
    void Update() { t -= Time.deltaTime; if (t <= 0 || !c || c.dead) { Destroy(this); return; } next -= Time.deltaTime; if (next > 0) return; next = .42f; Sfx.At(Sfx.Honk, c.transform.position + Vector3.up, .8f, 1.12f, 110); var f = c.transform.forward * (c.halfLength + .1f); foreach (float s in new[] { -1f, 1f }) { Fx.Glow(c.transform.position + f + c.transform.right * s * c.halfWidth * .8f + Vector3.up * .65f, Vector3.zero, .35f, .18f, new Color(1, .6f, .1f)); Fx.Glow(c.transform.position - f + c.transform.right * s * c.halfWidth * .8f + Vector3.up * .7f, Vector3.zero, .35f, .18f, new Color(1, .3f, .05f)); } }
    void OnDestroy() { if (l) Destroy(l); }
}

// A parked car: look round, the window, the alarm, the wires, away. Sometimes it is yours.
public class CarTheft : StreetCrime
{
    public override string What => "car theft"; Car car; bool yours; public bool wantYours;
    public override bool Prepare()
    {
        Car best = null; float bs = 1e9f; foreach (var c in Car.all)
        {
            if (!c || c.dead || c.burning || c.display || c.net || c.playerDriven || c.tracked || c.Military || c.police || c.Emergency || c.rare || Crime.Uses(c) || c.rb.linearVelocity.magnitude > .3f || c.driver || c.ai && !(c.ai.parked && c.owned)) continue; float d = D2(c.transform.position, G.PlayerPos); bool mine = c.owned; if (d < (forced ? 14 : 45) || d > (forced ? 130 : 200) || mine && (!wantYours && (forced || Random.value > .25f) || d < 35 || Homes.IsParked(c) || c == G.HeroCar && Save.mode == GameMode.Story)) continue; if (World.NearestEdge(c.transform.position, 45, true, 6, out _, out _) < 0) continue; float s = Mathf.Abs(d - 70) + Random.value * 40 - (mine && wantYours ? 500 : 0); if (s < bs) { bs = s; best = c; }
        }
        if (!best) { best = ParkedCar(G.PlayerPos, CarType.Sedan, Color.HSVToRGB(Random.value, .5f, .6f), forced ? 25 : 55, 190, true); if (!best) return false; if (best.ai) { Object.Destroy(best.ai); best.ai = null; } cars.Remove(best); best.handbrake = true; }
        car = best; yours = car.owned; pos = car.transform.position; if (!Hide(pos, 14, 40, out var at)) return false; bool two = Random.value < .6f; for (int i = 0; i < (two ? 2 : 1); i++) { var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at + new Vector3(i * 1.1f, 0, i * .7f), Yaw(at, pos), i == 0 && Random.value < .35f ? Gun.Pistol : Gun.Fists, Random.value < .2f); if (!m) return false; m.boss = i == 0; if (Random.value < .6f) m.Mask(1); } getaway = car; return true;
    }
    protected override IEnumerator Script()
    {
        var a = gang[0]; var b = gang.Count > 1 ? gang[1] : null; var door = Ped.DoorAt(car, 0); if (b) b.Go(Ped.DoorAt(car, 1) + car.transform.right * .8f, 1.5f, .6f); for (int k = 0; k < 3 && car && a && a.Able && D2(a.Pos, door) > 2; k++)
        {
            // stuck behind a wall or a fence: a few more tries, and where nobody looks (or the last time) he simply is at the door
            yield return Walk(a, door, 1.5f, .55f, 22); if (car && a && a.Able && D2(a.Pos, door) > 2 && (k == 2 || !G.Looks(a.Pos) && !G.Looks(door))) { a.transform.position = door + (door - car.transform.position).normalized * .5f; Crime.Picked++; }
        }
        if (!car || car.playerDriven || !a || !a.Able || D2(a.Pos, door) > 2) yield break; a.Say(CrimeLines.SNEAK, .5f); if (b) b.Stand(b.Pos + car.transform.right * 8); yield return LookRound(a, 3); if (car.playerDriven) yield break;
        a.Stand(car.transform.position); yield return Wait(.4f); if (!a || !a.Able) yield break; a.body.Act("Hook", 1.1f, .06f, .1f); yield return Wait(.2f); Window(car, -1); CrimeAlarm.On(car, 14); Hot(14); if (yours) { Notify.Push("Easygone", "The alarm of your car went off.", new Color(1, .6f, .4f)); Gps.Set(car.transform.position); } yield return Wait(.6f); if (car.playerDriven || !a.Able) yield break; a.Sit(car, 0); if (b && b.Able) { yield return Walk(b, Ped.DoorAt(car, 1), 2.6f, .7f, 8); if (b && b.Able && car && !car.playerDriven) b.Sit(car, 1); } yield return Until(() => !a || !a.Busy, 5); a.Say(CrimeLines.THIEF, .8f); yield return Wait(Random.Range(3f, 5.5f)); if (!a || !a.Riding || car.playerDriven) yield break;
        if (yours) { car.handbrake = false; Crime.Later(1, () => G.hud.Toast("YOUR CAR IS BEING STOLEN", new Color(1, .4f, .35f))); } taken = 1; Escape();
    }
    public override void Remove() { var c = car; bool gone = yours && c && !c.playerDriven && !c.dead && driving; base.Remove(); if (gone && c) YourCar.Lost(c); }
    protected override void OnEscape() { base.OnEscape(); foreach (var m in gang) if (m.Able && !m.Riding && car && !car.playerDriven) m.wantsOut = true; }
}

// Your stolen car turns up again somewhere else: Easygone's insurance brings it back for a fee.
public static class YourCar
{
    public static void Lost(Car c)
    {
        if (!c) return; c.handbrake = true; if (c.ai) { Object.Destroy(c.ai); c.ai = null; } var at = c.transform.position; for (int i = 0; i < 40; i++) if (World.RandomParking(Game.I.PlayerPos, 260, 900, out var p, out float yaw)) { bool free = true; foreach (var o in Car.all) if (o && o != c && (o.transform.position - p).sqrMagnitude < 30) free = false; if (!free) continue; c.transform.SetPositionAndRotation(p + Vector3.up * .2f, Quaternion.Euler(0, yaw, 0)); c.rb.position = c.transform.position; c.rb.rotation = c.transform.rotation; c.rb.linearVelocity = Vector3.zero; break; }
        c.health = Mathf.Clamp(c.health * .8f, 30, 100); Crime.Later(Random.Range(40f, 80f), () => { if (!c || c.playerDriven) return; int fee = Mathf.Min(Game.I.money, 250); Game.I.money -= fee; Notify.Push("Easygone", $"Found your car, a bit scratched. Insurance kept ${fee}. It is on your GPS.", new Color(1, .75f, .4f)); Gps.Set(c.transform.position); });
    }
}

// In the middle of traffic: a gun at the window of whoever has to wait.
public class CarJack : StreetCrime
{
    public override string What => "carjacking"; protected Car car; CrimeMan victim;
    static bool Fits(Car c) => c && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.ai.parked && c.driver && !c.driverDead && !c.dead && !c.net && !c.owned && !c.police && !c.Military && !c.Emergency && !c.playerDriven && c.type != CarType.Truck && !Crime.Uses(c);
    public override bool Prepare()
    {
        Car best = null; float bs = 1e9f; foreach (var c in Car.all) { if (!Fits(c)) continue; float d = D2(c.transform.position, G.PlayerPos), v = c.rb.linearVelocity.magnitude; if (d < (forced ? 14 : 40) || d > (forced ? 150 : 190)) continue; float s = v * 14 + d * .4f + Random.value * 25 - (c.ai.waiting ? 60 : 0); if (!Near(c.transform.position)) s += 400; if (s < bs) { bs = s; best = c; } }
        if (!best) return false; car = best; pos = car.transform.position; if (!Hide(pos, 8, 34, out var at)) return false; int n = Random.value < .5f ? 2 : 1; for (int i = 0; i < n; i++) { var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at + new Vector3(i, 0, i * .8f), Yaw(at, pos), i == 0 || Random.value < .4f ? Gun.Pistol : Gun.Fists, Random.value < .15f); if (!m) return false; m.p.armed?.Show(false); m.nerve = Mathf.Max(m.nerve, .3f); if (Random.value < .7f) m.Mask(Random.Range(0, 2)); } return true;
    }
    static bool Near(Vector3 p) => World.SnapToWalk(p, 26, out _, out _);
    protected override IEnumerator Script()
    {
        var a = gang[0]; float wait = 0; while (wait < 40 && a && a.Able) { wait += Time.deltaTime; if (!Fits(car) || D2(car.transform.position, a.Pos) > 45 && wait > 3) { Car n = null; float bd = 32; foreach (var c in Car.all) if (Fits(c) && (c.rb.linearVelocity.magnitude < 5 || c.ai.waiting)) { float d = D2(c.transform.position, a.Pos); if (d < bd) { bd = d; n = c; } } if (n) car = n; else { if (a.act != CrimeMan.Act.Stand) a.Stand(); yield return null; continue; } } bool slow = car.rb.linearVelocity.magnitude < 2.5f; var door = Ped.DoorAt(car, 0); float dd = D2(a.Pos, door); if (dd < 2 && slow) break; if (slow || dd < 12) { a.Go(door, dd > 9 && slow ? 4.2f : 2.4f, .6f); if (dd < 9 && a.p.armed) a.p.armed.Show(true); } else a.Stand(car.transform.position); if (dd < 13) { car.ai.cruise = 0; } yield return null; }
        if (!a || !a.Able || !Fits(car) || D2(a.Pos, Ped.DoorAt(car, 0)) > 3) { if (car && car.ai && car.ai.mode == CarAI.Mode.Traffic) car.ai.cruise = 13; yield break; }
        pos = car.transform.position; getaway = car; car.ai.parked = true; a.Aim(car.transform); a.Say(CrimeLines.JACK); Hot(12); Sfx.At(Sfx.Honk, pos, .8f, 1, 60, .5f); if (gang.Count > 1) gang[1].Go(Ped.DoorAt(car, 1), 4, .7f); yield return Wait(1.3f); if (!a.Able || !car || car.playerDriven) yield break; a.look = car.transform; a.Go(Ped.DoorAt(car, 0) - car.transform.right * 1.5f - car.transform.forward * 1.5f, 1.8f, .35f); yield return Wait(.9f); if (!a.Able || !car || car.playerDriven) yield break;
        var sc = ServiceCrew.FromDriver(car); if (sc) { var q = sc.ped; Object.Destroy(sc); q.enabled = true; victim = CrimeMan.Take(this, CrimeMan.Side.Folk, q); victim.Say(CrimeLines.MYCAR); } else if (car.driver) { G.EjectDriver(car.driver, car); car.driver = null; } yield return Wait(1.6f); if (victim) yield return Until(() => !victim || !victim.Busy, 3);
        if (victim && victim.Able) { if (Random.value < .12f && a.Able) { victim.Fight(a.p); victim.Say(CrimeLines.MYCAR); yield return Wait(3); } else { var v = victim; v.Go(v.Pos + (v.Pos - car.transform.position).normalized * 9, 4.6f, 1, () => { if (Random.value < .7f) v.Set(CrimeMan.Act.Phone); else v.Release(true); }); } }
        if (!a.Able || !car || car.playerDriven || car.dead) yield break; a.Go(Ped.DoorAt(car, 0), 3, .6f); yield return Until(() => !a || !a.Able || D2(a.Pos, Ped.DoorAt(car, 0)) < 1.3f, 4); if (!a || !a.Able) yield break; taken = 1; a.Sit(car, 0); if (gang.Count > 1 && gang[1].Able && D2(gang[1].Pos, Ped.DoorAt(car, 1)) < 2) gang[1].Sit(car, 1); yield return Until(() => !a || !a.Busy, 5); Escape();
    }
}

// The same to you: only when you wait somewhere, and you may keep your foot down.
public class JackYou : StreetCrime
{
    public override string What => "carjacking"; Car car;
    public override bool Prepare()
    {
        var pl = G.player; if (!pl.Driving || pl.car.tracked || pl.car.Military || pl.car.net || pl.car.rb.linearVelocity.magnitude > 2.5f || !forced && (G.wanted > 0 || Story.Running)) return false; car = pl.car; pos = car.transform.position; Vector3 at = pos; bool ok = false; for (int i = 0; i < 20 && !ok; i++) { var q = pos - car.transform.forward * Random.Range(9f, 18f) + car.transform.right * Random.Range(-9f, 9f); if (!Aliens.Ground(q, pos.y, out at) || G.ServiceInView(at)) continue; ok = true; } if (!ok && !Hide(pos, 8, 24, out at)) return false; for (int i = 0; i < 2; i++) { var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at + new Vector3(i * .9f, 0, 0), Yaw(at, pos), i == 0 ? Gun.Pistol : Gun.Fists); if (!m) return false; m.p.armed?.Show(false); m.Mask(i); } return true;
    }
    protected override IEnumerator Script()
    {
        var a = gang[0]; var b = gang[1]; var pl = G.player; for (float e = 0; e < 14; e += Time.deltaTime) { if (!a || !a.Able || pl.car != car || car.rb.linearVelocity.magnitude > 4.5f) yield break; var door = Ped.DoorAt(car, 0); a.Go(door, 3.2f, .7f); if (b && b.Able) b.Go(Ped.DoorAt(car, 1), 3.2f, .8f); if (D2(a.Pos, door) < 1.4f) break; yield return null; }
        if (!a || !a.Able || pl.car != car || D2(a.Pos, Ped.DoorAt(car, 0)) > 2.2f) yield break; if (a.p.armed) a.p.armed.Show(true); a.Aim(car.transform); G.hud.Say("Carjacker", CrimeLines.Pick(CrimeLines.JACK)); Hot(10); playerSaw = true; for (float e = 0; e < 2.2f; e += Time.deltaTime) { if (pl.car != car || car.rb.linearVelocity.magnitude > 5 || !a.Able) { if (a && a.Able && a.Armed && Random.value < .5f) { a.FightPlayer(); yield return Wait(3); } yield break; } yield return null; }
        car.handbrake = true; pl.ExitCar(); G.hud.Toast("YOUR CAR IS BEING STOLEN", new Color(1, .4f, .35f)); a.Go(Ped.DoorAt(car, 0) - car.transform.right * 1.6f - car.transform.forward * 1.6f, 1.8f, .35f); yield return Wait(2.4f); if (!a.Able || car.playerDriven) yield break; getaway = car; a.Sit(car, 0); if (b && b.Able) b.Sit(car, 1); yield return Until(() => !a || !a.Busy, 5); taken = 1; reward = 150; Escape();
    }
    public override void Remove() { var c = car; bool gone = c && c.owned && !c.playerDriven && !c.dead && driving; base.Remove(); if (gone && c) YourCar.Lost(c); }
}

// A wallet changes hands at gunpoint.
public class Mugging : StreetCrime
{
    public override string What => "mugging"; CrimeMan v;
    public override bool Prepare() { var q = Stranger(forced ? 10 : 35, forced ? 90 : 130); if (!q) return false; pos = q.transform.position; if (!Hide(pos, 9, 30, out var at)) return false; int n = Random.value < .4f ? 2 : 1; for (int i = 0; i < n; i++) { var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at + new Vector3(i, 0, .6f * i), Yaw(at, pos), Random.value < .6f ? Gun.Pistol : Gun.Fists); if (!m) return false; m.p.armed?.Show(false); if (Random.value < .6f) m.Mask(1); } v = CrimeMan.Take(this, CrimeMan.Side.Folk, q); v.Go(q.transform.position + q.transform.forward * 5, 1.2f, .6f); return true; }
    protected override IEnumerator Script()
    {
        var a = gang[0]; for (float e = 0; e < 26; e += Time.deltaTime) { if (!a || !a.Able || !v || !v.Able) yield break; if (v.There) v.Go(v.Pos + v.transform.forward * 5, 1.15f, .6f); float d = D2(a.Pos, v.Pos); if (d < 2.1f) break; a.Go(v.Pos, d > 8 ? 2.6f : 2f, 1.5f); for (int i = 1; i < gang.Count; i++) gang[i].Go(v.Pos - v.transform.forward * 1.8f, 2.2f, .9f); yield return null; }
        if (!a || !v || D2(a.Pos, v.Pos) > 3) yield break; pos = v.Pos; if (a.p.armed) a.p.armed.Show(true); a.Aim(v.transform); a.Say(CrimeLines.MUG); v.look = a.transform; v.Set(CrimeMan.Act.Hands); v.Say(CrimeLines.VICTIM); Hot(9); for (int i = 1; i < gang.Count; i++) gang[i].Stand(v.Pos); yield return Wait(3); if (!a.Able) yield break;
        if (Random.value < .15f && !a.Armed) { v.Fight(a.p); yield return Wait(5); if (!a.Able) yield break; } if (v && v.Able) { v.Set(CrimeMan.Act.Stand); v.Put(BodyPose.P.Give, 1.2f); } yield return Wait(1); if (!a.Able) yield break; a.Put(BodyPose.P.Give, .8f); taken = Random.Range(60, 420); a.cash += taken; yield return Wait(.7f); var w = v; Crime.Later(1.2f, () => { if (w && w.Able) { w.Say(CrimeLines.ROBBED); w.Set(CrimeMan.Act.Phone); } }); Escape();
    }
}

// Past on the run, and the bag is gone.
public class BagSnatch : StreetCrime
{
    public override string What => "bag snatching"; CrimeMan v;
    public override bool Prepare() { var q = Stranger(forced ? 10 : 25, forced ? 90 : 110); if (!q) return false; pos = q.transform.position; if (!Hide(pos, 12, 30, out var at)) return false; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at, Yaw(at, pos)); if (!m) return false; m.nerve = Random.Range(.1f, .5f); v = CrimeMan.Take(this, CrimeMan.Side.Folk, q); v.Go(q.transform.position + q.transform.forward * 5, 1.2f, .6f); return true; }
    protected override IEnumerator Script()
    {
        var a = gang[0]; for (float e = 0; e < 20; e += Time.deltaTime) { if (!a || !a.Able || !v || !v.Able) yield break; if (v.There) v.Go(v.Pos + v.transform.forward * 5, 1.15f, .6f); float d = D2(a.Pos, v.Pos); if (d < 1.1f) break; a.Go(v.Pos, d > 7 ? 2 : 5.2f, .8f); yield return null; }
        if (!a || !v || D2(a.Pos, v.Pos) > 2.2f) yield break; pos = v.Pos; a.body.Act("Jab", 1.3f, .04f, .08f); v.body.Hit(a.transform.forward, 1, .6f); taken = Random.Range(40, 260); a.Carry(taken); Hot(8); v.Say(CrimeLines.ROBBED); Escape(); if (Random.value < .5f) { v.foe = a.p; v.Set(CrimeMan.Act.Go); v.Go(a.Pos, 4.4f, 1); } var w = v; Crime.Later(4, () => { if (w && w.Able) w.Set(CrimeMan.Act.Phone); });
    }
}

// A bump, an apology, and a few steps later somebody misses something.
public class PickPocket : StreetCrime
{
    public override string What => "pickpocketing"; CrimeMan v;
    public override bool Prepare() { var q = Stranger(forced ? 10 : 18, forced ? 80 : 90); if (!q) return false; pos = q.transform.position; if (!Hide(pos, 8, 26, out var at)) return false; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at, Yaw(at, pos), Gun.Fists, Random.value < .4f); if (!m) return false; m.nerve = Random.Range(.05f, .4f); v = CrimeMan.Take(this, CrimeMan.Side.Folk, q); v.Go(q.transform.position + q.transform.forward * 6, 1.25f, .6f); return true; }
    protected override IEnumerator Script()
    {
        var a = gang[0]; for (float e = 0; e < 22; e += Time.deltaTime) { if (!a || !a.Able || !v || !v.Able) yield break; if (v.There) v.Go(v.Pos + v.transform.forward * 6, 1.2f, .6f); float d = D2(a.Pos, v.Pos); if (d < 1f) break; a.Go(v.Pos, d > 6 ? 2.2f : 1.7f, .75f); yield return null; }
        if (!a || !v || D2(a.Pos, v.Pos) > 2) yield break; pos = v.Pos; a.Put(BodyPose.P.Give, .6f); taken = Random.Range(20, 180); a.cash += taken; var off = a.Pos + a.transform.forward * 4 + a.transform.right * 3; a.Go(off, 1.7f, .6f); yield return Wait(Random.Range(3f, 6f)); if (!v || !v.Able || !a || !a.Able) yield break; pos = a.Pos; v.Stand(a.Pos); v.Say(CrimeLines.POCKET); Hot(0); if (D2(v.Pos, G.PlayerPos) < 40) playerSaw = true; yield return Wait(1.2f); if (!a.Able) yield break; Escape(); var w = v; Crime.Later(3, () => { if (w && w.Able) { w.Say(CrimeLines.ROBBED); w.Set(CrimeMan.Act.Phone); } });
    }
}

// Too much to drink.
public class Brawl : StreetCrime
{
    public override string What => "bar brawl"; float over;
    public override bool Prepare()
    {
        Vector3 at = G.PlayerPos; bool ok = false; for (int i = 0; i < 30 && !ok; i++) { if (!World.RandomWalkNear(G.PlayerPos, forced ? 18 : 30, forced ? 70 : 100, out int w, out float s)) continue; at = World.walks[w].Eval(s, out _); at.y = World.CURB; ok = !Crime.Seen(at) && !World.OnRoad(at.x, at.z); } if (!ok) return false; pos = at; int n = Random.Range(2, 5); for (int i = 0; i < n; i++) { var q = at + Quaternion.Euler(0, i * 360f / n, 0) * Vector3.forward * 1.3f; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, q, Yaw(q, at)); if (!m) return false; m.p.hp = m.hp0 = 70; m.nerve = .3f; } return true;
    }
    protected override IEnumerator Script()
    {
        foreach (var m in gang) m.Stand(pos); float w = Random.Range(2f, 6f); for (float e = 0; e < w; e += Time.deltaTime) { if (D2(G.PlayerPos, pos) < 25 || forced) break; yield return null; } gang[0].Say(CrimeLines.BRAWL); gang[0].body.Talk(2, 2); yield return Wait(1.6f); gang[1].Say(CrimeLines.BRAWL); gang[1].body.Talk(2, 2); yield return Wait(1.4f); Hot(5); for (int i = 0; i < gang.Count; i++) gang[i].Fight(gang[(i ^ 1) < gang.Count ? i ^ 1 : 0].p);
        for (float e = 0; e < 40; e += Time.deltaTime) { int up = 0; foreach (var m in gang) if (m && m.Able) up++; if (up < 2) { over += Time.deltaTime; if (over > 2.5f) break; } else foreach (var m in gang) if (m.Able && (m.act != CrimeMan.Act.Fight || !m.foe || m.foe.Down || m.foe.Dead)) { CrimeMan o = null; foreach (var x in gang) if (x != m && x.Able && !x.Down && (o == null || Random.value < .4f)) o = x; if (o) m.Fight(o.p); else m.Stand(pos); } foreach (var m in gang) if (m && m.p && m.p.hp < 14 && !m.Down) m.p.hp = 14; yield return null; }
        yield return Wait(1); Escape();
    }
    protected override bool HoldOut(CrimeMan m) => false;
}

// Two gangs, one corner.
public class GangFight : StreetCrime
{
    public override string What => "gang shooting"; readonly List<CrimeMan> other = new List<CrimeMan>();
    public override bool Prepare()
    {
        Vector3 at = G.PlayerPos; bool ok = false; for (int i = 0; i < 40 && !ok; i++) { if (!World.RandomWalkNear(G.PlayerPos, forced ? 40 : 75, forced ? 110 : 170, out int w, out float s)) continue; at = World.walks[w].Eval(s, out _); at.y = World.CURB; ok = !Crime.Seen(at); } if (!ok) return false; pos = at; if (!Hide(at, 2, 12, out var a) || !Hide(at, 22, 42, out var b)) return false; pos = (a + b) * .5f; for (int i = 0; i < 6; i++) { var q = (i < 3 ? a : b) + new Vector3(Random.Range(-1.5f, 1.5f), 0, Random.Range(-1.5f, 1.5f)); var m = CrimeMan.Make(this, CrimeMan.Side.Crook, q, Yaw(q, i < 3 ? b : a), Random.value < .25f ? Gun.Smg : Gun.Pistol); if (!m) return false; m.p.armed?.Show(false); m.Mask(i < 3 ? 1 : 0); m.nerve = Random.Range(.35f, .95f); if (i >= 3) other.Add(m); } return true;
    }
    bool Side(CrimeMan m) => other.Contains(m); CrimeMan Enemy(CrimeMan m) { CrimeMan b = null; float bd = 70; foreach (var x in gang) if (x && x.Able && Side(x) != Side(m)) { float d = D2(x.Pos, m.Pos); if (d < bd) { bd = d; b = x; } } return b; }
    protected override IEnumerator Script()
    {
        var mid = pos; foreach (var m in gang) m.Go(mid + (m.Pos - mid).normalized * 9, 1.7f, 2); yield return Wait(5); gang[0].Say(CrimeLines.GANG); if (other.Count > 0) other[0].Say(CrimeLines.GANG); yield return Wait(1.5f); foreach (var m in gang) if (m && m.p && m.p.armed) m.p.armed.Show(true); Hot(30); want = 2;
        for (float e = 0; e < 32; e += Time.deltaTime) { int a = 0, b = 0; foreach (var m in gang) if (m && m.Able) { if (Side(m)) b++; else a++; } if (a == 0 || b == 0) break; foreach (var m in gang) if (m && m.Able && m.act != CrimeMan.Act.Flee && (m.act != CrimeMan.Act.Fight || !m.foe || m.foe.Dead || CrimeMan.Of(m.foe) is CrimeMan x && x && x.gaveUp) && !m.foePlayer) { var o = Enemy(m); if (o) m.Fight(o.p); else m.Set(CrimeMan.Act.Flee); if (m.p.hp < 35 && Random.value < .02f) m.Set(CrimeMan.Act.Flee); } if (cops.Count > 0) break; yield return null; }
        Escape();
    }
    protected override void OnEscape() { foreach (var m in gang) if (m && m.Able && m.act != CrimeMan.Act.Fight) m.Set(CrimeMan.Act.Flee); }
}

// Two fast cars, no rules.
public class StreetRace : StreetCrime
{
    public override string What => "street race"; CrimeMan second; Car rival; CarAI ra, rb; float lap;
    public override bool Prepare()
    {
        var a = ParkedCar(G.PlayerPos, CarType.Sport, Color.HSVToRGB(Random.value, .9f, .8f), 55, 190, true); if (!a) return false; pos = a.transform.position; var b = Car.Spawn(CarType.Sport, pos - a.transform.forward * 8, a.transform.eulerAngles.y, Color.HSVToRGB(Random.value, .9f, .9f)); cars.Add(b); rival = b; getaway = a; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, pos + a.transform.right * 2.5f, 0); var n = CrimeMan.Make(this, CrimeMan.Side.Crook, b.transform.position + b.transform.right * 2.5f, 0); if (!m || !n) return false; second = n; m.Sit(a, 0); n.Sit(b, 0); m.nerve = n.nerve = .35f; return true;
    }
    protected override IEnumerator Script()
    {
        yield return Wait(1.5f); foreach (var c in new[] { getaway, rival }) { if (!c) yield break; Sfx.At(Sfx.EngStart, c.transform.position, .8f, 1.1f, 80); } yield return Wait(2); Hot(0); Escape(); Race(rival); for (float e = 0; e < 1; e += Time.deltaTime) yield return null;
    }
    void Race(Car c) { if (!c || c.dead || c.playerDriven) return; c.handbrake = c.brakeHold = false; var ai = c.ai ? c.ai : c.gameObject.AddComponent<CarAI>(); int e = World.NearestEdge(c.transform.position, 60, true, 6, out _, out _); if (e < 0) return; var E = World.edges[e]; if (Vector3.Dot(E.dir, c.transform.forward) < -.2f && E.rev >= 0) e = E.rev; ai.Init(CarAI.Mode.Traffic, e, World.edges[e].lanes - 1, 26); ai.Flee(); rb = ai; }
    protected override void Getaway(float dt) { base.Getaway(dt); lap += dt; if (rb && Time.frameCount % 90 == 0) rb.Flee(); if (getaway && getaway.ai && lap < 40 && Time.frameCount % 90 == 0) getaway.ai.Flee(); if (!reported && reportT < 0 && lap > 8 && Random.value < dt * .1f) Report("CARS RACING", 1); if (second && second.Riding && rival && (lap > 45 || rival.dead)) { if (!Crime.Seen(rival.transform.position)) second.away = true; } }
}

// A bag and an envelope in a quiet corner. They do not like an audience, and sometimes the police know about it.
public class HandOver : StreetCrime
{
    public override string What => "black market deal"; bool raid;
    public override bool Prepare()
    {
        Vector3 at = G.PlayerPos; float yaw = 0; bool ok = false; for (int i = 0; i < 30 && !ok; i++) { if (!World.RandomParking(G.PlayerPos, forced ? 35 : 60, forced ? 120 : 190, out at, out yaw)) continue; ok = !Crime.Seen(at); foreach (var c in Car.all) if (c && (c.transform.position - at).sqrMagnitude < 25) ok = false; } if (!ok) return false; pos = at; raid = Random.value < .5f; var car = Car.Spawn(CarType.Suv, at + Vector3.up * .2f, yaw, new Color(.05f, .05f, .06f)); car.handbrake = true; cars.Add(car); getaway = car; Vector3 f = car.transform.forward, r = car.transform.right; for (int i = 0; i < 4; i++) { var q = at - f * (car.halfLength + 1.6f + (i % 2) * .2f) + r * (i < 2 ? -1 : 1) * (.7f + (i % 2) * .9f); var m = CrimeMan.Make(this, CrimeMan.Side.Crook, q, Yaw(q, at - f * 5), Random.value < .6f ? Gun.Pistol : Gun.Fists); if (!m) return false; m.p.armed?.Show(false); m.nerve = Random.Range(.3f, .8f); } return true;
    }
    protected override IEnumerator Script()
    {
        var c = (gang[0].Pos + gang[2].Pos) * .5f; foreach (var m in gang) m.Stand(c); float wait = 0; while (wait < 60 && D2(G.PlayerPos, pos) > 75 && !forced) { wait += Time.deltaTime; yield return null; } gang[0].Say(CrimeLines.DEAL); gang[0].body.Talk(2, 0); yield return Wait(3); gang[2].Say(CrimeLines.DEAL); yield return Wait(2); taken = Random.Range(3000, 9000); gang[2].Carry(taken); gang[0].Put(BodyPose.P.Give, 1.4f); gang[2].Put(BodyPose.P.Give, 1.4f); phase = Phase.Hot; if (raid) Report("UNDERCOVER TIP", 2);
        for (float e = 0; e < 26; e += Time.deltaTime) { float d = D2(G.PlayerPos, c); if (d < 11 && !G.player.InCar) { playerSaw = true; foreach (var m in gang) if (m.Able && m.Armed) { m.Say(CrimeLines.SHOO); m.p.armed.Show(true); m.Aim(G.player.transform); break; } for (float x = 0; x < 5; x += Time.deltaTime) { if (D2(G.PlayerPos, c) > 16) break; yield return null; } if (D2(G.PlayerPos, c) < 9) { foreach (var m in gang) if (m.Able && m.Armed && m.nerve > .5f) m.FightPlayer(); yield return Wait(6); } break; } yield return null; }
        gang[0].Say(CrimeLines.GOGO, .5f); Escape();
    }
    protected override void OnEscape() { base.OnEscape(); for (int i = 2; i < gang.Count; i++) { if (gang[i].Able) { gang[i].wantsOut = false; if (gang[i].act != CrimeMan.Act.Fight) gang[i].Set(CrimeMan.Act.Flee); } } }
}

// A cash machine, a crowbar, not much patience.
public class AtmBreak : StreetCrime
{
    public override string What => "cash machine break-in";
    public override bool Prepare() { RobPlace best = null; float bd = forced ? 400 : 230; foreach (var p in Robbery.places) if (p.kind == RobKind.Atm && !p.Closed && !Crime.Busy(p)) { float d = D2(p.pos, G.PlayerPos); if (d > (forced ? 8 : 40) && d < bd) { bd = d; best = p; } } if (best == null) return false; place = best; pos = best.pos; where = best.name; if (!Hide(pos, 9, 34, out var at)) return false; int n = Random.Range(1, 3); for (int i = 0; i < n; i++) { var m = CrimeMan.Make(this, CrimeMan.Side.Crook, at + new Vector3(i, 0, i * .6f), Yaw(at, pos), i == 1 ? Gun.Pistol : Gun.Fists); if (!m) return false; m.p.armed?.Show(false); m.Mask(0); } return true; }
    protected override IEnumerator Script()
    {
        var a = gang[0]; var b = gang.Count > 1 ? gang[1] : null; if (b) b.Go(pos + place.Out * 2.6f, 1.6f, .8f); yield return Walk(a, pos + place.Out * .25f, 1.6f, .7f, 50); if (!a || !a.Able || D2(a.Pos, pos) > 3) yield break; if (b) b.Stand(pos + place.Out * 9); yield return LookRound(a, 2); Hot(8); place.alarmed = true; float need = Random.Range(9f, 14f); for (float e = 0, hit = 0; e < need; e += Time.deltaTime) { if (!a.Able) yield break; a.Stand(place.till); hit -= Time.deltaTime; if (hit <= 0) { hit = Random.Range(.8f, 1.2f); a.body.Act("Hook", 1.1f, .06f, .12f); Sfx.At(Sfx.Clang, place.till, .9f, Random.Range(.8f, 1.1f), 60); } if (e > 3 && !reported && Random.value < Time.deltaTime * .2f) Report("ALARM AT " + place.name.ToUpper(), 1); yield return null; }
        taken = Robbery.Amount(place); place.cooldown = 300; LootBag.Throw(place.till + place.Out * .3f, place.Out + Vector3.up, Mathf.Max(20, taken / 5), new RobInfo { place = place.name, kind = "recovered", pos = pos }, true); a.Carry(taken - taken / 5); a.Put(BodyPose.P.Give, 1); if (!reported) Report("ALARM AT " + place.name.ToUpper(), 1); yield return Wait(1.2f); a.Say(CrimeLines.GOGO); Escape();
    }
}

// Somebody who should not be driving: no lights, no lanes, and whoever is in the way is hit and left there.
public class HitRun : StreetCrime
{
    public override string What => "hit-and-run"; float go; bool hit;
    public override bool Prepare() { var c = ParkedCar(G.PlayerPos, Random.value < .5f ? CarType.Pickup : CarType.Sedan, Color.HSVToRGB(Random.value, .4f, .5f), forced ? 30 : 55, 190, true); if (!c) return false; getaway = c; pos = c.transform.position; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, Services.DoorSpot(c, 0), 0); if (!m) return false; m.nerve = .3f; m.Sit(c, 0); return true; }
    protected override IEnumerator Script() { yield return Wait(1.2f); if (!getaway) yield break; Sfx.At(Sfx.EngStart, pos, .8f, 1, 70); yield return Wait(1.2f); DriveOff(); Hot(0); for (float e = 0; e < 30 && !hit; e += Time.deltaTime) { Drunk(); if (!getaway || getaway.playerDriven || !Fleeing) break; pos = getaway.transform.position; yield return null; } Report(hit ? "HIT AND RUN" : "RECKLESS DRIVING", 2); Escape(); }
    void Drunk() { var c = getaway; if (!c || !c.ai) return; go += Time.deltaTime; if (Time.frameCount % 70 == 0) c.ai.Flee(); foreach (var q in Ped.all) if (q && !hit && q.st == Ped.State.Knocked && q.HurtAgo < 1.5f && !q.hurtByPlayer && (q.Center - c.transform.position).sqrMagnitude < 110) { hit = true; if (Crime.D2(q.Center, G.PlayerPos) < 90) playerSaw = true; Services.Send("ambulance", q.Center, true); } }
    protected override void Getaway(float dt) { Drunk(); base.Getaway(dt); }
}

// A nice car, a man beside it, and a price that is too good.
public class Fence : StreetCrime
{
    public override string What => "stolen car sale"; Car car; int price; bool asked, sold;
    public override bool Prepare()
    {
        Vector3 at = pos; float yaw = 0; bool ok = false; for (int i = 0; i < 30 && !ok; i++) { if (!World.RandomParking(G.PlayerPos, forced ? 25 : 40, forced ? 110 : 160, out at, out yaw)) continue; ok = !Crime.Seen(at); foreach (var c in Car.all) if (c && (c.transform.position - at).sqrMagnitude < 25) ok = false; } if (!ok) return false; pos = at; car = Car.Spawn(Random.value < .6f ? CarType.Sport : CarType.Suv, at + Vector3.up * .2f, yaw, Color.HSVToRGB(Random.value, .85f, .7f)); car.handbrake = true; cars.Add(car); price = Random.Range(6, 22) * 100; var m = CrimeMan.Make(this, CrimeMan.Side.Crook, Services.DoorSpot(car, 0), car.transform.eulerAngles.y - 90); if (!m) return false; m.nerve = .2f; return true;
    }
    protected override IEnumerator Script()
    {
        var m = gang[0]; for (float e = 0; e < 130; e += Time.deltaTime)
        {
            if (!m || !m.Able || !car || sold) yield break; float d = D2(G.PlayerPos, m.Pos); if (d < 9) m.Stand(G.PlayerPos + Vector3.up * 1.5f); if (!asked && d < 2.7f && !G.player.InCar && !G.hud.Talking && !G.menu && !G.busy && G.wanted == 0) { asked = true; G.hud.Talk("Stranger", $"Psst. You like her? Keys are right here. ${price:N0}, no paper, no questions.", new List<(string, System.Action)> { ($"Buy the car (${price:N0})", Buy), ("Where did you get it?", () => { G.hud.Say("Stranger", "It fell off a very large truck."); asked = false; }), ("I am calling the police", () => { G.hud.Say("Stranger", "Whoa, whoa. No need for that!"); Hot(0); Report("YOU CALLED IT IN", 1); reward = 120; playerHelped = true; Escape(); }), ("No thanks", () => G.hud.Say("Stranger", "Your loss, friend.")) }); } else if (asked && d > 12) asked = false; yield return null;
        }
    }
    void Buy()
    {
        var m = gang.Count > 0 ? gang[0] : null; if (G.money < price) { G.hud.Say("Stranger", "Come back with money. Real money."); asked = false; return; } G.money -= price; sold = true; car.owned = true; cars.Remove(car); G.hud.Toast($"CAR KEYS  -${price:N0}", new Color(1, .85f, .45f)); Sfx.Play(Sfx.Cash, .8f); G.hud.Say("Stranger", "Pleasure. We never met."); taken = price; if (m) { m.cash = price; m.Go(m.Pos + (m.Pos - G.PlayerPos).normalized * 30, 1.6f, 1); } if (Random.value < .25f) Crime.Later(40, () => { if (car && !car.dead) Notify.Push("Unknown number", "That car you bought? Its owner is looking for it. Have it repainted.", new Color(1, .6f, .4f)); });
    }
}
