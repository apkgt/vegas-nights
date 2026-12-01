using System.Collections.Generic;
using UnityEngine;

// One car in the whole city is special: the electric roadster with the air tank. Every game it is tucked away behind some other
// building; the big map only shows the area people talk about. Get close enough to see it and it is marked for good.
public static class RareCar
{
    public static Car car; public static bool found, driven; static Vector3 hint; static float goneT, lookT, tipT; public static bool Tip => tipT > 0; const float RADIUS = 240; static Game G => Game.I;

    public static bool Place(Vector3? force = null)
    {
        found = driven = false; Vector3 best = Vector3.zero; float by = 0, bs = -1e9f;
        if (force.HasValue) { best = force.Value; bs = 0; }
        else for (int i = 0; i < 500 && bs < 9; i++)
        {
            if (!World.RandomParking(World.spawn, 750, 4700, out var p, out var yaw) || !World.InBounds(p, -180)) continue; float s = Random.value; if (World.Lake(p) || World.OnRoad(p.x, p.z)) continue;
            // tucked in: a wall close by, away from the big roads, nothing standing there already
            if (Physics.CheckBox(p + Vector3.up * 1.15f, new Vector3(1.35f, .75f, 2.6f), Quaternion.Euler(0, yaw, 0), Game.GroundMask | 1 << Game.LProp | 1 << Game.LCar, QueryTriggerInteraction.Ignore)) continue;
            if (World.NearestWall(p, 18, 3, out var wp, out var wn, out _)) { float d = Vector3.Distance(new Vector3(p.x, 0, p.z), wp); s += d > 3.5f && d < 12 ? 6 : 1; if (d < 3) continue; } if (World.NearestEdge(p, 55, true, 3, out _, out _) < 0) s += 4; if (s > bs) { bs = s; best = p; by = yaw; }
        }
        if (bs < -1e8f) { Debug.LogWarning("[RARE] no hiding place"); return false; }
        car = Car.Spawn(CarType.Roadster, best, by, new Color(.52f, .012f, .018f)); car.rare = true; car.handbrake = true; float a = Random.value * 6.283f, r = Random.Range(40f, 170f); hint = best + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r; Debug.Log($"[RARE] hidden at {best} score {bs:0.0}, hint {r:0} m off"); return true;
    }
    // what the map may show: the rumour's circle, or the car itself once it has been seen
    public static bool Rumour(out Vector3 c, out float r, out bool exact)
    {
        c = hint; r = RADIUS; exact = found; if (!car || car.dead) return false; if (found) { c = car.transform.position; return G.player.car != car; } return true;
    }
    public static void Tick(float dt)
    {
        if (!car || car.dead || car.Sinking) { goneT += dt; if (goneT > 240) { goneT = 0; if (Place()) G.hud.Toast("A NEW RUMOUR IS ON YOUR MAP", new Color(1, .5f, .45f)); } return; } goneT = 0;
        if (tipT > 0) { tipT -= dt; if (G.player.car == car) G.hud.Prompt("Hold <b>Shift</b> thrusters      Hold <b>Q</b> lift off"); }
        if (G.player.car == car) { if (!driven) { driven = found = true; car.owned = true; tipT = 9; G.hud.Toast("TESLA ROADSTER", new Color(1, .85f, .5f)); Sfx.Play(Sfx.Chime, .7f); } return; }
        if (found) return; lookT -= dt; if (lookT > 0) return; lookT = .3f; var pp = G.PlayerPos; var p = car.transform.position; float d = Vector3.Distance(pp, p); if (d > 42) return;
        if (d > 14 && Physics.Linecast(G.cam.transform.position, p + Vector3.up * .9f, Game.GroundMask, QueryTriggerInteraction.Ignore)) return; found = true; Sfx.Play(Sfx.Jackpot, .9f); G.hud.Big("RARE FIND", new Color(1, .82f, .48f), 2.6f); G.hud.Toast("YOU FOUND THE TESLA ROADSTER", new Color(1, .85f, .5f));
    }
}
