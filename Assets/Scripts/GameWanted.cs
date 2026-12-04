using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WeaponDrop { public GameObject go; public Gun gun; public float t; public bool armor; }

// Crime and punishment. Heat builds up with every crime and turns into stars:
//   1  patrol cars, officers on foot try to arrest you          4  SWAT trucks, two helicopters
//   2  officers shoot                                            5  the army: soldiers, tanks and gunships
//   3  a lot more police, road blocks and a helicopter          6  the army pulls out: the visitors hunt you (Aliens.cs)
// Get out of everybody's sight for long enough and they give up.
public partial class Game
{
    [Header("Combat")] public GameObject[] weaponModels; public GameObject carPickup, heliPolice, heliMilitary, tankModel, truckMilitary;
    public Material tPartLit, tPartAdd, tPartAlpha, mDecal;
    public const int STARS = 6; static readonly float[] HEAT = { 0, 10, 30, 70, 140, 240, 400 }, HIDE = { 0, 14, 19, 26, 34, 42, 50 };
    static readonly int[] CARS = { 0, 2, 4, 9, 10, 5, 0 }, SWATCARS = { 0, 0, 0, 0, 3, 1, 0 }, FOOT = { 0, 3, 6, 14, 20, 26, 0 }, HELIS = { 0, 0, 0, 1, 2, 2, 0 };
    [System.NonSerialized] public float heat, armor, hurtFlash; [System.NonSerialized] public Vector3 hurtFrom; [System.NonSerialized] public int kills, copKills;
    public readonly List<WeaponDrop> drops = new List<WeaponDrop>();
    float seenT = 99, unitT, heliT, armyT, blockT, shotHeatT, dropT; Vector3 lastSeen; bool announcedHeli;
    public bool Lethal => wanted >= 2;
    public float SinceSeen => seenT;
    // where the police believe the player is
    public Vector3 Pursuit => Oddities.Decoy ?? (seenT < 2.5f ? PlayerPos : lastSeen);
    public void Seen() { if (Oddities.Blind) return; seenT = 0; lastSeen = PlayerPos; }

    // ------------------------------------------------------------------ heat
    static readonly string[] NEWS = { "", "WANTED", "POLICE ARE SHOOTING TO KILL", "POLICE HELICOPTER INBOUND", "SWAT DEPLOYED", "THE ARMY HAS BEEN CALLED IN", "THE ARMY IS PULLING OUT" };
    public void AddHeat(float h, string why = null)
    {
        if (busy) return; h = Oddities.Heat(h); int before = wanted; heat = Mathf.Min(heat + h, 460); Seen(); int w = 0; for (int i = 1; i <= STARS; i++) if (heat >= HEAT[i]) w = i;
        if (w > wanted) { wanted = w; evadeT = 0; hud.StarPop(); }
        if (wanted > before) { hud.Toast(wanted >= 3 || why == null ? NEWS[wanted] : why, new Color(1, .45f, .45f)); if (wanted >= 3) Sfx.Play(Sfx.Chime, .5f, .6f); if (wanted == STARS) { PullOut(); Aliens.Begin(); } }
    }
    public void AddWanted(int n, string why) { float t = HEAT[Mathf.Clamp(wanted + n, 0, STARS)]; AddHeat(Mathf.Max(0, t - heat), why); }
    public void SetStars(int n) { if (n < STARS && Aliens.Active) Aliens.End(); heat = HEAT[Mathf.Clamp(n, 0, STARS)]; if (n == 0) ClearWanted(); else { wanted = 0; AddHeat(0); } }
    public void ClearWanted()
    {
        wanted = 0; heat = 0; evadeT = 0; seenT = 99; evading = false; Aliens.End(); PullOut();
    }
    // everybody who was after the player goes home
    void PullOut()
    {
        foreach (var c in police)
            if (c)
            {
                c.SetSiren(false); if (!c.ai) continue; c.ai.parked = false; c.ai.mode = CarAI.Mode.Traffic; c.ai.cruise = 13;
                if (!c.driver && !c.tracked && !c.dead) c.SetDriver(HumanBody.Create(false, Crew(c), c.transform.position, 0));
            }
        police.Clear(); foreach (var cp in cops) if (cp && !cp.Dead) cp.StandDown(); cops.Clear();
        foreach (var h in Helicopter.all) if (h && !h.dead) h.Leave();
    }
    static Outfit Crew(Car c) => c.Military ? Outfit.Soldier() : c.type == CarType.Suv ? Outfit.Swat() : Outfit.Cop();

    // ------------------------------------------------------------------ director
    bool InView(Vector3 p) { var v = cam.WorldToViewportPoint(p + Vector3.up); if (v.z < 0 || v.x < -.05f || v.x > 1.05f || v.y < -.1f || v.y > 1.1f) return false; return !Physics.Linecast(cam.transform.position, p + Vector3.up * 1.5f, GroundMask, QueryTriggerInteraction.Ignore); }
    int HiddenEdge(Vector3 p, float rmin, float rmax)
    {
        int any = -1; for (int i = 0; i < 9; i++) { int e = World.RandomEdgeNear(p, rmin, rmax); if (e < 0) continue; any = e; var E = World.edges[e]; if (!InView(E.At(E.len * .5f))) return e; }
        return any >= 0 && Vector3.Distance(World.edges[any].pa, cam.transform.position) > 150 ? any : -1;
    }
    Car SpawnUnit(Ped.Unit u, bool tank = false)
    {
        int e = HiddenEdge(Pursuit, tank ? 80 : 100, tank ? 190 : 230); if (e < 0) return null; var E = World.edges[e];
        if (Vector3.Dot(E.dir, Pursuit - E.pa) < 0 && E.rev >= 0 && World.edges[E.rev].traffic) { e = E.rev; E = World.edges[e]; }
        var mid = E.At(E.len * .5f) + E.right * E.LaneOffset(0); foreach (var o in Car.all) if (o && (o.transform.position - mid).sqrMagnitude < (u == Ped.Unit.Soldier ? 90 : 45)) return null;
        var type = tank ? CarType.Tank : u == Ped.Unit.Soldier ? CarType.Truck : u == Ped.Unit.Swat ? CarType.Suv : CarType.Police;
        var c = Car.Spawn(type, E.pa, 0, u == Ped.Unit.Swat ? new Color(.025f, .026f, .03f) : new Color(.06f, .06f, .07f), true); CarAI.Place(c, e, 0, E.len * .5f);
        var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Police, e, 0, tank ? 15 : u == Ped.Unit.Soldier ? 24 : 40); ai.standoff = tank ? 26 : u == Ped.Unit.Soldier ? 26 : u == Ped.Unit.Swat ? 19 : Lethal ? 15 : 8;
        c.crew = tank ? 0 : u == Ped.Unit.Soldier ? 6 : u == Ped.Unit.Swat ? 4 : 2; if (!tank) c.SetDriver(HumanBody.Create(false, Crew(c), c.transform.position, 0)); if (u != Ped.Unit.Soldier) c.SetSiren(true);
        police.Add(c); return c;
    }
    public void Deploy(Car c)
    {
        if (!c || c.dead || c.crew <= 0) return; int room = FOOT[wanted] - cops.Count; if (room <= 0) return; int n = Mathf.Min(c.crew, room);
        var u = c.type == CarType.Truck ? Ped.Unit.Soldier : c.type == CarType.Suv ? Ped.Unit.Swat : Ped.Unit.Patrol; var t = c.transform; Vector3 r = t.right, f = t.forward;
        for (int i = 0; i < n; i++)
        {
            int side = i % 2 == 0 ? -1 : 1; var pos = c.type == CarType.Truck ? t.position - f * (c.halfLength + .8f + (i / 3) * .9f) + r * ((i % 3) - 1) * .85f : t.position + r * side * (c.halfWidth + .6f) + f * (.35f - (i / 2) * 1.05f);
            pos.y = Physics.Raycast(pos + Vector3.up * 2, Vector3.down, out var g, 5, GroundMask, QueryTriggerInteraction.Ignore) ? g.point.y : 0; var p = Ped.SpawnCop(pos, u); p.home = c; p.transform.rotation = Quaternion.LookRotation(r * side); cops.Add(p); if (c.type != CarType.Truck) Boarding.From(p.body, c, i < 2 ? i : 5 - i);
        }
        c.crew -= n; if (c.driver && !c.driverDead) { Destroy(c.driver.gameObject); c.driver = null; } if (c.ai) c.ai.parked = true; c.QuietSiren();
    }
    // officers run back to their car when the player drives off
    public void Board(Ped p)
    {
        var c = p.home; cops.Remove(p); if (c && !c.dead) { c.crew++; bool more = false; foreach (var o in cops) if (o && o.home == c && !o.Dead) more = true; if (!more || c.crew >= 2) { if (!c.driver) { c.SetDriver(HumanBody.Create(false, Crew(c), c.transform.position, 0)); c.driverDead = false; } if (c.ai) c.ai.parked = false; if (!c.Military) c.SetSiren(true); } }
        Destroy(p.gameObject);
    }
    void Roadblock()
    {
        var pc = player.car; int e = World.NearestEdge(pc.transform.position, 25, true, 4, out float t, out _); if (e < 0) return; if (Vector3.Dot(World.edges[e].dir, pc.transform.forward) < 0) { int rv = World.edges[e].rev; if (rv < 0) return; t = World.edges[e].len - t; e = rv; }
        float left = 225 - (World.edges[e].len - t); int guard = 0; while (left > 0 && guard++ < 30) { int nx = CarAI.PickNext(e, null); if (nx < 0) return; e = nx; left -= World.edges[e].len; }
        var E = World.edges[e]; if (E.len < 16 || E.cls > 5) return; float at = Mathf.Clamp(E.len + left, 7, E.len - 7); var c0 = E.At(at); foreach (var o in Car.all) if (o && o.police && D2(o.transform.position, c0) < 60) return;
        int n = Mathf.Clamp(Mathf.RoundToInt(E.halfW * 2 / 5.6f), 2, 4); float yaw = Mathf.Atan2(E.dir.x, E.dir.z) * Mathf.Rad2Deg; var u = wanted >= 4 ? Ped.Unit.Swat : Ped.Unit.Patrol;
        for (int i = 0; i < n; i++)
        {
            var p = c0 + E.right * ((i - (n - 1) * .5f) * 5.5f) + E.dir * ((i & 1) * 1.3f); foreach (var o in Car.all.ToArray()) if (o && o.ai && !o.police && !o.playerDriven && D2(o.transform.position, p) < 5) { Car.all.Remove(o); Destroy(o.gameObject); }
            var c = Car.Spawn(CarType.Police, p, yaw + 90 + Random.Range(-14f, 14f), new Color(.06f, .06f, .07f)); var ai = c.gameObject.AddComponent<CarAI>(); ai.Init(CarAI.Mode.Police, e, 0, 40); ai.parked = true; ai.standoff = 15; c.SetSiren(true); c.QuietSiren(); police.Add(c);
            if (cops.Count < FOOT[wanted]) { var q = p + E.dir * 2.6f; q.y = World.CURB; var cp = Ped.SpawnCop(q, u); cp.home = c; cp.hold = 5; cp.transform.rotation = Quaternion.LookRotation(-E.dir); cops.Add(cp); }
        }
    }
    void UpdateWanted(float dt)
    {
        Vector3 pp = PlayerPos; seenT += dt; shotHeatT -= dt; if (hurtFlash > 0) hurtFlash = Mathf.Max(0, hurtFlash - dt * 1.4f);
        for (int i = police.Count - 1; i >= 0; i--) { var c = police[i]; if (!c || c.playerDriven || c.dead || !c.ai) police.RemoveAt(i); }
        cops.RemoveAll(x => !x || x.Dead);
        if (wanted == 0) return; if (wanted < STARS) {
        // patrol cars already in traffic join in; everybody else is called in from out of sight
        foreach (var c in Car.all) if (c && c.police && !c.dead && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.Military && !c.playerDriven && D2(c.transform.position, pp) < 140) { c.ai.mode = CarAI.Mode.Police; c.ai.cruise = 40; c.ai.standoff = Lethal ? 15 : 8; c.crew = 2; c.SetSiren(true); police.Add(c); }
        int nCar = 0, nSwat = 0, nTruck = 0, nTank = 0; foreach (var c in police) { if (c.type == CarType.Tank) nTank++; else if (c.type == CarType.Truck) nTruck++; else { if (c.type == CarType.Suv) nSwat++; nCar++; } }
        unitT -= dt;
        if (unitT <= 0)
        {
            unitT = wanted >= 3 ? .8f : 1.8f;
            if (wanted == 5 && nTank < 2 && kindT(ref armyT, 9)) SpawnUnit(Ped.Unit.Soldier, true);
            else if (wanted == 5 && nTruck < 4) SpawnUnit(Ped.Unit.Soldier);
            else if (nSwat < SWATCARS[wanted]) SpawnUnit(Ped.Unit.Swat);
            else if (nCar < CARS[wanted]) SpawnUnit(Ped.Unit.Patrol);
        }
        bool kindT(ref float t, float every) { if (Time.time < t) return false; t = Time.time + every; return true; }
        heliT -= dt; int nh = 0; foreach (var h in Helicopter.all) if (h && !h.dead && !h.Leaving) { if (wanted >= 5 && !h.military) h.Leave(); else nh++; }
        if (heliT <= 0 && nh < HELIS[wanted]) { heliT = 11; Helicopter.Spawn(wanted >= 5, Pursuit); }
        if (wanted >= 3 && player.InCar && player.car.Speed > 13 && !player.car.tracked) { blockT -= dt; if (blockT <= 0) { blockT = Random.Range(13f, 22f); if (nCar < CARS[wanted] + 5) Roadblock(); } }
        }
        // crews get out when they have caught up
        float ps = player.InCar ? player.car.rb.linearVelocity.magnitude : 0; float nd = 1e9f;
        foreach (var c in police)
        {
            float d = D2(c.transform.position, pp); nd = Mathf.Min(nd, d); if (c.tracked) { TankFight(c, d, dt); continue; } if (c.type == CarType.Truck) TruckGun(c, d, dt);
            float reach = c.type == CarType.Truck ? 46 : c.type == CarType.Suv ? 34 : Lethal ? 30 : 22; if (player.InCar && ps > 3.5f) reach = 0; else if (player.InCar && wanted == 1) reach = 13;
            if (c.crew > 0 && d < reach && c.rb.linearVelocity.magnitude < 3.2f && (c.ai.los || d < 12)) Deploy(c);
            else if (c.ai && !c.ai.parked && c.crew > 0 && d < reach * .8f && c.ai.los && c.rb.linearVelocity.magnitude < 7) c.ai.standoff = Mathf.Max(c.ai.standoff, d + 2);
            if (c.ai && c.ai.parked && c.crew > 0 && !c.driver && player.InCar && ps > 6 && d > 60) { c.SetDriver(HumanBody.Create(false, Crew(c), c.transform.position, 0)); c.ai.parked = false; if (!c.Military) c.SetSiren(true); }
        }
        foreach (var c in cops) nd = Mathf.Min(nd, D2(c.transform.position, pp));
        // out of everybody's sight for long enough: they give up
        evading = seenT > 3; if (evading) { evadeT += dt; lastSeen += new Vector3(Mathf.Sin(Time.time * .31f), 0, Mathf.Cos(Time.time * .27f)) * dt * 2.2f; if (evadeT > HIDE[wanted]) { ClearWanted(); hud.Toast(wanted == 0 && Aliens.presence > .3f ? "THEY LOST YOU" : "LOST THE COPS", new Color(.5f, 1, .6f)); return; } } else evadeT = Mathf.Max(0, evadeT - dt * 3);
        // arrest (one star only: above that they shoot)
        if (player.InCar && wanted == 1) { if (nd < 7.5f && ps < 2.5f) { bustT += dt; if (bustT > 2.6f) Busted(); } else bustT = Mathf.Max(0, bustT - dt); } else bustT = 0;
        copT = Mathf.Max(0, copT - dt * .6f);
    }
    public float EvadeLeft => wanted > 0 ? Mathf.Clamp01(1 - evadeT / HIDE[wanted]) : 1;
    void TankFight(Car c, float d, float dt)
    {
        if (busy || !c.ai) return; var tp = PlayerPos + Vector3.up * (player.InCar ? .7f : 1f); float off = c.AimGun(c.ai.los || d < 60 ? tp : c.transform.position + c.transform.forward * 60 + Vector3.up * 2, dt, 30);
        if (!c.ai.los || d > 130) return; if (off < 2.2f && d > 14 && Random.value < dt * .8f) c.FireCannon(false); if (off < 25 && d < 75 && Mathf.Repeat(Time.time + c.phase, 4.2f) < 1.5f) c.FireMG(false, tp + Random.insideUnitSphere * .4f, 2f);
    }
    // roof gun of an army truck: covers a 100 degree arc in front
    void TruckGun(Car c, float d, float dt)
    {
        if (busy || !c.ai || !c.ai.los || !c.muzzleT || d > 95 || d < 6) return; var tp = PlayerPos + Vector3.up * (player.InCar ? .7f : 1f); if (c.AimGun(tp, dt, 70) > 14) return;
        if (Mathf.Repeat(Time.time + c.phase, 4.6f) < 1.2f && c.GunTick(.1f)) Combat.Fire(Combat.Def(Gun.Rifle), c.muzzleT.position, (tp + Random.insideUnitSphere * .5f - c.muzzleT.position).normalized, 2.2f + PlayerMove * .07f, .26f, null, c, false);
    }
    float PlayerMove => player.InCar ? player.car.rb.linearVelocity.magnitude : player.Speed;
    public void CopContact(float dt)
    {
        if (busy || Lethal || HumanShield.Active) return; if (player.InCar && player.car.rb.linearVelocity.magnitude > 2) return; copT += dt * 1.6f; if (copT > 2.2f) Busted();
    }

    // ------------------------------------------------------------------ crimes
    bool Witness(Vector3 at, float r) { foreach (var p in Ped.all) if (p && !p.Dead && p.st != Ped.State.Knocked && D2(p.transform.position, at) < r) return true; foreach (var c in Car.all) if (c && c.ai && c.driver && !c.driverDead && D2(c.transform.position, at) < r) return true; return false; }
    public void ShotHeard(Vector3 at)
    {
        PanicAround(at, 46, true); foreach (var c in Car.all) if (c && c.ai && c.ai.mode == CarAI.Mode.Traffic && !c.police && (c.transform.position - at).sqrMagnitude < 26 * 26 && Random.value < .25f) c.ai.Flee();
        if (shotHeatT > 0) return; shotHeatT = .55f; bool copNear = false; foreach (var c in police) if (c && D2(c.transform.position, at) < 120) copNear = true; foreach (var c in cops) if (c && D2(c.transform.position, at) < 120) copNear = true;
        if (wanted > 0) { if (copNear) AddHeat(.6f); } else if (!Crime.Excused(at) && Witness(at, 75)) AddHeat(3.4f, "SHOTS FIRED");
    }
    public void Hostage(Ped p) { PanicAround(p.transform.position, 26); AddHeat(p.cop ? 20 : 10, p.cop ? "OFFICER TAKEN HOSTAGE" : "HOSTAGE TAKEN"); }
    public void OnPedShot(Ped p, bool died) { hud.HitMark(died); if (p.unit == Ped.Unit.Alien || p.wild) return; if (Crime.Fair(p)) { Crime.Struck(p, died); return; } if (!died) AddHeat(p.cop ? 10 : 6, p.cop ? "SHOOTING AT AN OFFICER" : "ASSAULT"); }
    public void OnPedKilled(Ped p, bool byPlayer)
    {
        if (p.unit == Ped.Unit.Alien) { Aliens.OnKilled(p, byPlayer); return; } if (p.cop) cops.Remove(p); PanicAround(p.transform.position, 30); if (!byPlayer) return; kills++; if (p.wild) return; if (Crime.Fair(p)) { Crime.Struck(p, true); return; } if (p.cop) copKills++;
        AddHeat(p.unit == Ped.Unit.Soldier ? 26 : p.unit == Ped.Unit.Swat ? 24 : p.unit == Ped.Unit.Patrol && p.cop ? 22 : 12, p.cop ? "OFFICER DOWN" : "MURDER");
    }
    float carShotT; public void OnCarShot(Car c) { hud.HitMark(false, true); if (Time.time < carShotT) return; carShotT = Time.time + .5f; if (c.police || c.Military) AddHeat(4, "SHOOTING AT AN OFFICER"); else if (c.driver && !c.driverDead) AddHeat(2); }
    public void OnDriverKilled(Car c, bool cop, bool byPlayer) { PanicAround(c.transform.position, 30); if (byPlayer) { hud.HitMark(true); kills++; if (cop) copKills++; AddHeat(cop ? 22 : 12, cop ? "OFFICER DOWN" : "MURDER"); } }
    public void OnCarDestroyed(Car c, bool cop, bool byPlayer, bool wasPlayers) { police.Remove(c); PanicAround(c.transform.position, 60, true); if (byPlayer && !wasPlayers) AddHeat(c.tracked ? 45 : cop ? 22 : 10, cop ? "POLICE VEHICLE DESTROYED" : "EXPLOSION REPORTED"); }
    public void OnHeliDown(Helicopter h, bool byPlayer) { if (byPlayer) { hud.HitMark(true); hud.Toast("HELICOPTER DOWN", new Color(1, .7f, .3f)); AddHeat(50); heliT = 16; } }

    // ------------------------------------------------------------------ the player gets hurt
    public void HurtBullet(float dmg, Vector3 from)
    {
        if (busy || HumanShield.Block(dmg, from) || godMode) return; dmg = Armor.Take(dmg, from, Armor.inBlast); if (dmg <= .01f) { hurtFrom = from; return; } hurtFlash = Mathf.Min(1, hurtFlash + .35f + dmg * .01f); hurtFrom = from; hurtT = 8; health -= dmg; player.Flinch(from, dmg); rig.shake = Mathf.Max(rig.shake, .12f); if (health <= 0) { health = 0; deathVel = (PlayerPos - from).normalized * 2.4f; Hospitalized(); }
    }
    [System.NonSerialized] public bool godMode; Vector3 deathVel;
    public void BlastPlayer(float dmg, Vector3 vel) { if (busy) return; deathVel = vel; float h0 = health; Armor.inBlast = true; HurtBullet(dmg, PlayerPos - vel); Armor.inBlast = false; if (!busy && dmg > 12 && (!Armor.Bulwark && !Armor.Exo || h0 - health > 30)) player.Collapse(vel, false); }
    public void Hurt(float dmg)
    {
        if (busy || godMode) return; health -= dmg; hurtT = 8; hurtFlash = Mathf.Min(1, hurtFlash + .4f); hurtFrom = Vector3.zero; rig.shake = Mathf.Max(rig.shake, .3f);
        if (health <= 0) { health = 0; Hospitalized(); }
    }
    void Busted()
    {
        if (busy) return; busy = true; bustT = 0; copT = 0; int fine = Mathf.Min(money, 100 + money / 10); money -= fine;
        hud.Big("BUSTED", new Color(.4f, .6f, 1f), 3.6f); hud.Toast($"FINE  -${fine:N0}", new Color(1, .45f, .45f)); player.Confiscate(); Armor.Busted(); StartCoroutine(Respawn(World.policeHQ, 3.5f));
    }
    void Hospitalized()
    {
        if (busy) return; busy = true; Armor.Died(); int fee = Mathf.Min(money, 250); money -= fee; if (player.InCar && !player.car.dead) { } else if (!player.InCar) player.Collapse(deathVel, true); deathVel = Vector3.zero;
        hud.Big("HOSPITALIZED", new Color(1f, .3f, .35f), 4.4f); hud.Toast($"HOSPITAL BILL  -${fee:N0}", new Color(1, .45f, .45f)); if (!Online.On) Time.timeScale = .45f; StartCoroutine(Respawn(Online.On ? Online.RespawnAt() : World.hospital, 4.4f));
    }
    // pulled up into a saucer: they let you go again, far out in the desert
    public void Abducted()
    {
        if (busy) return; busy = true; int take = Mathf.Min(money, 200 + money / 10); money -= take; hud.Big("ABDUCTED", Aliens.GLOW, 4.4f); hud.Toast($"THEY TOOK  ${take:N0}", Aliens.GLOW); Sfx.Play(Sfx.AlienArrive, .8f, 1.3f); if (player.InCar) player.ExitCar(true); hurtFlash = 0; player.body.SetVisible(false);
        var at = new Vector3(World.BX + Random.Range(160f, 330f), 0, Random.Range(-2600f, 2600f)); at.y = World.GroundH(at.x, at.z) + .2f; StartCoroutine(Respawn(at, 4.2f));
    }
    IEnumerator Respawn(Vector3 at, float delay)
    {
        for (float t = 0; t < delay; t += Time.unscaledDeltaTime) { if (t > 1.6f && !paused) Time.timeScale = Mathf.MoveTowards(Time.timeScale, 1, Time.unscaledDeltaTime); yield return null; }
        while (paused && !Online.On) yield return null; Time.timeScale = 1; ClearWanted(); foreach (var c in new List<Ped>(Ped.all)) if (c && c.cop && !c.Dead) Destroy(c.gameObject); player.Revive(); player.body.SetVisible(true); player.Teleport(at, 0); health = 100; hurtFlash = 0; rig.yaw = 0; busy = false;
    }

    // ------------------------------------------------------------------ dropped weapons
    public void DropWeapon(Gun g, Vector3 pos)
    {
        if (g == Gun.Fists || drops.Count > 30) return; float y = Physics.Raycast(pos + Vector3.up, Vector3.down, out var h, 4, GroundMask, QueryTriggerInteraction.Ignore) ? h.point.y : 0;
        var go = new GameObject("drop " + g); go.transform.SetPositionAndRotation(new Vector3(pos.x, y + .035f, pos.z), Quaternion.Euler(0, Random.Range(0, 360f), 0)); var m = Combat.Model(Combat.Def(g).model, go.transform); if (m) m.transform.localRotation = Quaternion.Euler(0, 0, 88);
        drops.Add(new WeaponDrop { go = go, gun = g, t = 75 });
    }
    void UpdateDrops(float dt)
    {
        dropT -= dt; if (dropT > 0) return; dropT = .1f; var pp = PlayerPos;
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            var d = drops[i]; d.t -= .1f; if (!d.go) { drops.RemoveAt(i); continue; } if (d.t <= 0) { Destroy(d.go); drops.RemoveAt(i); continue; }
            if (player.InCar || player.IsDown || (d.go.transform.position - pp).sqrMagnitude > 1.5f * 1.5f) continue;
            var def = Combat.Def(d.gun); bool had = player.has[(int)d.gun]; player.Give(d.gun, def.thrown ? 1 : Mathf.Max(def.style == GunStyle.Plain || def.energy ? 6 : 1, def.mag)); hud.Toast((had ? "AMMO: " : "PICKED UP: ") + def.name.ToUpper(), new Color(1, .85f, .5f)); Sfx.Play(Sfx.Reload, .5f, 1.2f); Destroy(d.go); drops.RemoveAt(i);
        }
    }
    // Keeps the streets populated and the number of bodies and wrecks bounded.
    void CleanUp(Vector3 pp)
    {
        int bodies = 0, live = 0, traffic = 0; Ped oldest = null; float od = -1;
        foreach (var p in Ped.all.ToArray())
        {
            if (!p) continue; if (!p.Dead) { if (!p.cop && !p.temp) live++; else if (p.temp && D2(p.transform.position, pp) > 45 && !Visible(p)) Destroy(p.gameObject); continue; }
            bodies++; bool vis = Visible(p); if ((p.DeadFor > 50 && !vis && !Services.Needs(p.Center)) || D2(p.Center, pp) > 200) { Destroy(p.gameObject); bodies--; continue; } float a = p.DeadFor + (vis ? 0 : 60); if (a > od) { od = a; oldest = p; }
        }
        if (bodies > 26 && oldest) Destroy(oldest.gameObject);
        for (int i = 0; i < 2 && live < Gfx.Peds; i++, live++) if (World.RandomWalkNear(pp, 90, 230, out int path, out float s)) { var q = World.walks[path].Eval(s, out _); if (!InView(q)) Ped.Spawn(path, s, Random.value < .45f, Outfit.Random()); }
        int wrecks = 0; Car old = null; float oa = -1; var kill = new List<Car>();
        foreach (var c in Car.all)
        {
            if (!c) continue; float d = D2(c.transform.position, pp); if (c.dead) { wrecks++; if (c.WreckAge > 30 && (d > 120 || !Visible(c)) && !Services.Needs(c.transform.position)) kill.Add(c); else if (c.WreckAge > oa) { oa = c.WreckAge; old = c; } continue; }
            if (c.Military && !c.net && !c.owned && !c.playerDriven && (!c.ai || c.ai.mode == CarAI.Mode.Traffic) && d > 70 && !Visible(c)) { kill.Add(c); continue; }
            if (c.police && !c.playerDriven && c.ai && c.ai.mode == CarAI.Mode.Police && d > 300 && !Visible(c)) { kill.Add(c); police.Remove(c); continue; }
            if (!c.police && c.ai && c.ai.mode == CarAI.Mode.Traffic) traffic++;
        }
        if (wrecks > 12 && old && old.WreckAge > 12) kill.Add(old); foreach (var c in kill) { Car.all.Remove(c); Destroy(c.gameObject); }
        if (traffic < Gfx.Traffic - 3 && !Online.Follower) { int e = HiddenEdge(pp, 120, 300); if (e >= 0) SpawnTrafficAt(e, RandomType()); }
        foreach (var cp in cops.ToArray()) if (cp && D2(cp.transform.position, pp) > 130 && !Visible(cp)) { cops.Remove(cp); if (cp.home && !cp.home.dead) { cp.home.crew++; } Destroy(cp.gameObject); }
    }
}
