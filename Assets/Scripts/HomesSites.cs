using System.Collections.Generic;
using UnityEngine;

// Where a home can stand: an empty lot beside a quiet street, the roof of a tower with a street door, a place to park.
public static partial class World
{
    static readonly string[] SOFT = { "agave", "yucca", "bougainvillea_hedge", "boxwood", "desert_shrub", "oleander", "grass_tuft" };
    // parks, parking lots, pools and lakes are taken (areas 0 to 4)
    static bool OnArea(Vector2 q) { foreach (var a in data.areas) { if (a.k == 5 || a.p == null || a.p.Length < 6) continue; float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f; for (int i = 0; i + 1 < a.p.Length; i += 2) { float x = a.p[i], z = a.p[i + 1]; if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z; } if (q.x < x0 || q.x > x1 || q.y < z0 || q.y > z1) continue; bool c = false; int n = a.p.Length / 2; for (int i = 0, j = n - 1; i < n; j = i++) { float xi = a.p[i * 2], zi = a.p[i * 2 + 1], xj = a.p[j * 2], zj = a.p[j * 2 + 1]; if ((zi > q.y) != (zj > q.y) && q.x < (xj - xi) * (q.y - zi) / (zj - zi) + xi) c = !c; } if (c) return true; } return false; }
    // pos: the middle of the front edge, just behind the pavement; into: from the street into the lot. drive: where the driveway runs (x from, x to)
    public static bool FindLot(Vector3 at, float maxD, float w, float d, float drive0, float drive1, out Vector3 pos, out Vector3 into)
    {
        pos = at; into = Vector3.forward; var cand = new List<(float d, Vector3 p, Vector3 r)>();
        foreach (int ei in new List<int>(GridNear(edgeGrid, 40, at, maxD))) { var e = edges[ei]; if (!e.traffic || e.cls < 3 || e.cls > 4 || e.len < 30 || e.pa.y > .3f || e.pb.y > .3f) continue; for (float t = 13; t < e.len - 13; t += 5) { var p = Flat(e.At(t)) + e.right * (e.halfW + 4.1f); float dd = Vector3.Distance(p, Flat(at)); if (dd < maxD && InBounds(p, -45)) cand.Add((dd, p, e.right)); } }
        cand.Sort((a, b) => a.d.CompareTo(b.d)); int tries = 0, good = 0; bool have = false;
        foreach (var (dd, p, r) in cand)
        {
            if (++tries > 3000) break; var x = new Vector3(r.z, 0, -r.x); if (!LotClear(p, r, x, w, d)) continue; var rot = Quaternion.LookRotation(r);
            if (OnArea(new Vector2(p.x + r.x * d * .5f, p.z + r.z * d * .5f)) || OnArea(new Vector2(p.x + r.x * 2, p.z + r.z * 2)) || OnArea(new Vector2(p.x + r.x * d + x.x * w * .4f, p.z + r.z * d + x.z * w * .4f)) || OnArea(new Vector2(p.x + r.x * d - x.x * w * .4f, p.z + r.z * d - x.z * w * .4f))) continue;
            if (Physics.CheckBox(p + r * (d * .5f) + Vector3.up * 2.3f, new Vector3(w * .5f, 1.9f, d * .5f), rot, Game.GroundMask, QueryTriggerInteraction.Ignore)) continue; bool taken = false;
            for (float z = -3.4f; z < 6 && !taken; z += 1.7f) taken = Props.Taken(p + x * (drive0 + drive1) * .5f + r * z, (drive1 - drive0) * .5f + .2f) || Props.Taken(p - x * .7f + r * Mathf.Max(0, z), 1.1f); for (float z = 5.5f; z < d && !taken; z += 2.4f) for (float q = -w * .42f; q < w * .44f && !taken; q += 2.6f) taken = Props.Taken(p + x * q + r * z, 1.5f); if (taken) continue;
            // nothing that only grows there on the driveway or the path either; if every lot has a bush, the first one will do
            if (!have) { have = true; pos = p; into = r; } if (++good > 4) break; var mid = p + x * (drive0 + drive1) * .5f + r * 1.2f; bool bush = false; foreach (var n in SOFT) { if (!Props.Nearest(n, mid, out var b)) continue; var l = b - p; float lx = Vector3.Dot(l, x), lz = Vector3.Dot(l, r); if (lx > drive0 - .4f && lx < drive1 + .4f && lz > -4.2f && lz < 7) bush = true; } if (bush) continue; pos = p; into = r; return true;
        }
        return have;
    }
    static bool LotClear(Vector3 p, Vector3 r, Vector3 x, float w, float d)
    {
        if (!FreeSpot(p + r * (d * .5f), 1.3f) || Lake(p + r * (d * .5f))) return false; for (int k = 0; k < 4; k++) if (!FreeSpot(p + x * ((k % 2 == 0 ? -.5f : .5f) * (w - 1.2f)) + r * (k < 2 ? .6f : d - .6f), 1.3f)) return false;
        for (int iz = 0; iz < 9; iz++) for (int ix = -4; ix <= 4; ix++) { var q = p + x * (ix * (w / 2 - .6f) / 4) + r * (.6f + iz * (d - 1.2f) / 8); if (!FreeSpot(q, 1.3f) || Lake(q)) return false; } return true;
    }

    // a flat roof with room for w x d metres at its edge, nothing taller on it or in front of it, and a front at street level for the lift
    public static bool FindRoof(Vector3 at, float maxD, float hmin, float hmax, float w, float d, Vector3 view, out Vector3 pos, out Vector3 outw, out ShopUnit lobby)
    {
        pos = at; outw = Vector3.forward; lobby = null; var list = new List<(float d, int bi)>();
        foreach (int bi in new List<int>(GridNear(bldGrid, 80, at, maxD))) { if (bpoly[bi] == null || bh[bi] < hmin || bh[bi] > hmax) continue; var b = data.buildings[bi]; if (b.r != 0 || b.k == 1 || b.k == 3 || b.k == 4 || b.k == 5 || b.m > .5f) continue; float dd = Vector3.Distance(Flat(bcen[bi]), Flat(at)); if (dd < maxD) list.Add((dd, bi)); }
        list.Sort((a, b) => a.d.CompareTo(b.d));
        foreach (var (dd, bi) in list)
        {
            var p = bpoly[bi]; float h = bh[bi], best = .6f; Vector3 bp = Vector3.zero, bn = Vector3.zero; var tall = new List<int>(); foreach (int o in new List<int>(GridNear(bldGrid, 80, bcen[bi], 130))) if (o != bi && bpoly[o] != null && bh[o] > h - 1) tall.Add(o);
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], e = p[(i + 1) % p.Length] - a; float L = e.magnitude; if (L < w * .6f) continue; e /= L; var n = new Vector2(e.y, -e.x);
                foreach (float f in new[] { .5f, .35f, .65f, .25f, .75f })
                {
                    var m = a + e * (L * f); bool ok = true; for (int iy = 0; iy < 6 && ok; iy++) for (int ix = -4; ix <= 4 && ok; ix++) { var q = m + e * (ix * w / 8) - n * (1.5f + iy * d / 5); if (!InPoly(q, p)) ok = false; else foreach (int o in tall) if (bh[o] > h + .2f && InPoly(q, bpoly[o])) { ok = false; break; } } if (!ok) continue;
                    int block = 0; for (int k = 1; k < 12; k++) { var q = m + n * (k * 9); foreach (int o in tall) if (InPoly(q, bpoly[o])) block++; } var v = new Vector2(view.x, view.z) - m; float s = Vector2.Dot(n, v.normalized) - block * .5f; if (s > best) { best = s; bp = new Vector3(m.x, h, m.y); bn = new Vector3(n.x, 0, n.y); }
                }
            }
            if (bn == Vector3.zero) continue; ShopUnit door = null; float bd = 1e9f; foreach (int id in new List<int>(Near(shopGrid, bcen[bi], 130))) { var u = shopUnits[id]; if (u.bld != bi || u.off || u.pos.y > .06f || !FrontClear(u, 0)) continue; int e = NearestEdge(u.pos + u.nrm * 6, 60, true, 4, out _, out float ed); float s = e >= 0 ? ed : 80; if (s < bd) { bd = s; door = u; } }
            if (door == null) continue; pos = bp; outw = bn; lobby = door; return true;
        }
        return false;
    }

    // a place for a car close by: on a parking lot, otherwise at the kerb
    public static void FindParking(Vector3 at, float maxD, List<Vector3> not, out Vector3 pos, out float yaw)
    {
        float best = maxD; pos = at; yaw = 0; bool ok = false;
        foreach (var l in lots) { if (Vector3.Distance(Flat(l.c), Flat(at)) > maxD + 120) continue; for (int k = 0; k + 2 < l.tris.Count; k += 3) { var q = (l.p[l.tris[k]] + l.p[l.tris[k + 1]] + l.p[l.tris[k + 2]]) / 3; var w = new Vector3(q.x, 0, q.y); float d = Vector3.Distance(w, Flat(at)); if (d >= best || d < 3 || OnRoad(w.x, w.z) || Props.Taken(w, 2) || !FreeSpot(w, 2.2f)) continue; bool clash = false; foreach (var o in not) if (Vector3.Distance(Flat(o), w) < 5) clash = true; if (clash) continue; best = d; pos = w + Vector3.up * .03f; yaw = l.yaw + 90; ok = true; } }
        if (ok) return; int e = NearestEdge(at, 90, true, 5, out float t, out _); if (e < 0) return; var E = edges[e]; float sd = Vector3.Dot(at - E.At(t), E.right) >= 0 ? 1 : -1; foreach (float off in new[] { 0f, 7, -7, 14, -14, 21, -21 }) { var p = E.At(Mathf.Clamp(t + off, 4, Mathf.Max(4, E.len - 4))) + E.right * (sd * (E.halfW - 1.15f)); bool clash = false; foreach (var o in not) if (Vector3.Distance(Flat(o), Flat(p)) < 6) clash = true; pos = p; yaw = Mathf.Atan2(E.dir.x * sd, E.dir.z * sd) * Mathf.Rad2Deg; if (!clash) return; }
    }
}

// The shop fronts that are opened up belong to the robberies: homes take theirs from the same list, so nobody gets in anybody's way.
public static partial class Robbery
{
    public static World.ShopUnit HomeFront(Vector3 at, float maxD, float depth, float doorX) { var u = Front(at, maxD, depth, doorX, true) ?? Front(at, maxD, depth, doorX); if (u == null) return null; u.off = true; taken.Add(u); used.Add((u, depth)); return u; }
    public static void HomeDoor(World.ShopUnit u) { u.off = true; used.Add((u, .6f)); }
    public static void OpenAgain() => World.OpenShops(taken);
}
