"""Convert OpenStreetMap extracts (Overpass JSON) of central Las Vegas into the game's map file.

Map data (c) OpenStreetMap contributors, available under the Open Database License (ODbL).
Usage: python3 osm_to_game.py <osm_dir> <out_json>
  expects q1.json (roads, body+nodes), q2.json (buildings, geom), q3.json (areas, geom), q4.json (POIs, center)
"""
import collections, heapq, json, math, re, sys, time
from collections import Counter, defaultdict

OSM, OUT = sys.argv[1], sys.argv[2]
LAT0, LON0 = 36.1305, -115.1675
KX, KZ = math.cos(math.radians(LAT0)) * 111320.0, 110540.0
def proj(lat, lon): return ((lon - LON0) * KX, (lat - LAT0) * KZ)
def r1(v): return round(v, 1)
def load(n): return json.load(open(f"{OSM}/{n}.json"))["elements"]

def num(s, default=None):
    if s is None: return default
    m = re.match(r"\s*(-?[0-9]+(?:[.,][0-9]+)?)", str(s))
    return float(m.group(1).replace(",", ".")) if m else default

# ------------------------------------------------------------------ geometry helpers
def ring_xy(geom):
    pts = [proj(g["lat"], g["lon"]) for g in geom if g]
    if len(pts) > 1 and math.hypot(pts[0][0] - pts[-1][0], pts[0][1] - pts[-1][1]) < .05: pts = pts[:-1]
    return pts
def area(p): return .5 * sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))
def simplify(p, tol=.35):
    if len(p) < 4: return p
    out = []
    for i in range(len(p)):
        a, b, c = p[i - 1], p[i], p[(i + 1) % len(p)]
        cr = abs((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])) / max(1e-6, math.hypot(c[0] - a[0], c[1] - a[1]))
        if cr > tol or math.hypot(b[0] - a[0], b[1] - a[1]) > 40: out.append(b)
    return out if len(out) >= 3 else p
def ccw(p): return p if area(p) > 0 else p[::-1]
def centroid(p): return (sum(x for x, _ in p) / len(p), sum(z for _, z in p) / len(p))
def inside(pt, poly):
    x, z = pt; c = False; j = len(poly) - 1
    for i in range(len(poly)):
        xi, zi = poly[i]; xj, zj = poly[j]
        if (zi > z) != (zj > z) and x < (xj - xi) * (z - zi) / (zj - zi) + xi: c = not c
        j = i
    return c
def flat(p): return [v for x, z in p for v in (r1(x), r1(z))]
def rings(e):
    if e["type"] == "way": return [ring_xy(e.get("geometry", []))]
    out = []
    for m in e.get("members", []):
        if m.get("role") in ("outer", "") and m.get("geometry"):
            rg = ring_xy(m["geometry"])
            if len(rg) >= 3: out.append(rg)
    return out

# ------------------------------------------------------------------ buildings
q2 = load("q2")
HOUSE = {"house", "detached", "residential", "semidetached_house", "terrace", "bungalow", "garage", "garages", "shed"}
parts, outlines = [], []
for e in q2:
    t = e.get("tags", {})
    for rg in rings(e):
        if len(rg) < 3 or abs(area(rg)) < 4: continue
        (parts if "building:part" in t else outlines).append((rg, t, e["id"]))
cell = defaultdict(list)
for rg, t, i in parts:
    cx, cz = centroid(rg); cell[(int(cx // 100), int(cz // 100))].append((cx, cz))
def has_parts(rg):
    xs = [x for x, _ in rg]; zs = [z for _, z in rg]
    for gx in range(int(min(xs) // 100), int(max(xs) // 100) + 1):
        for gz in range(int(min(zs) // 100), int(max(zs) // 100) + 1):
            for pt in cell.get((gx, gz), []):
                if inside(pt, rg): return True
    return False
blds = []
stats = Counter()
for rg, t, i in parts + [o for o in outlines if not has_parts(o[0])]:
    b = t.get("building:part") or t.get("building") or "yes"
    a = abs(area(rg))
    h = num(t.get("height")); lv = num(t.get("building:levels")); mh = num(t.get("min_height")); ml = num(t.get("building:min_level"))
    if h is None and lv is not None: h = lv * 3.3 + 1.0
    if h is None:
        if b in ("roof", "carport"): h = 5.0
        elif b in HOUSE or (b == "yes" and a < 260): h = 4.6 + (i % 7) * .25
        elif b == "apartments": h = 11 + (i % 5)
        elif b in ("retail", "commercial", "supermarket"): h = 7 + (i % 4)
        elif b in ("industrial", "warehouse"): h = 9
        elif b == "hotel": h = 28
        elif a > 6000: h = 14 + (i % 5) * 2
        else: h = 6 + (i % 6) * .8
    if mh is None and ml is not None: mh = ml * 3.3
    mh = mh or 0.0
    if b in ("roof", "carport") and mh == 0: mh = max(0.0, h - .6)
    roof = {"pyramidal": 1, "dome": 2}.get(t.get("roof:shape"), 0)
    kind = 3 if b in ("roof", "carport") else 1 if (b in HOUSE or (b == "yes" and a < 260)) else 2 if h >= 38 else 4 if b in ("industrial", "warehouse") else 0
    name = t.get("name", "")
    if name == "Eiffel Tower": kind = 5
    stats[kind] += 1
    blds.append(dict(p=flat(ccw(simplify(rg))), h=round(h, 1), m=round(mh, 1), r=roof, k=kind, n=name if h > 40 or kind == 5 else "", id=i % 100000))

# ------------------------------------------------------------------ roads
q1 = load("q1"); nodes = {e["id"]: (e["lat"], e["lon"]) for e in q1 if e["type"] == "node"}; pos = {n: proj(*v) for n, v in nodes.items()}
CLS = {"motorway": 0, "trunk": 1, "primary": 1, "secondary": 2, "tertiary": 3, "unclassified": 4, "residential": 4, "living_street": 4,
       "motorway_link": 5, "trunk_link": 5, "primary_link": 5, "secondary_link": 5, "tertiary_link": 5, "service": 6, "pedestrian": 7}
SKIP_SERVICE = {"parking_aisle", "drive-through", "emergency_access"}
LOOP = ("Vegas Loop", "Encore Loop", "Resorts World Connector", "Westgate Connector")      # car tunnels of the convention centre: underground
roads = []; dropped = Counter()
for w in (e for e in q1 if e["type"] == "way"):
    t = w.get("tags", {}); hw = t.get("highway")
    if hw not in CLS or t.get("area") == "yes": continue
    if hw == "service" and t.get("service") in SKIP_SERVICE: continue
    ns = [n for n in w["nodes"] if n in nodes]; ns = [n for i, n in enumerate(ns) if i == 0 or n != ns[i - 1]]
    if len(ns) < 2: continue
    c = CLS[hw]; bridge = t.get("bridge") not in (None, "no"); layer = int(num(t.get("layer"), 1 if bridge else 0)); tun = t.get("tunnel") if t.get("tunnel") not in (None, "no") else None
    # the ground is flat, so nothing can run below it: tunnels of service roads and the Loop go; underpasses of real streets become crossings
    if any(k in t.get("name", "") for k in LOOP) or t.get("name") == "Loop": dropped["loop"] += 1; continue
    if tun and (c >= 6 or c == 4 and tun != "building_passage"): dropped["tunnel " + tun] += 1; continue
    if not tun and layer < 0 and not bridge and c >= 6: dropped["below ground"] += 1; continue
    under = bool(tun) and tun != "building_passage" or tun == "building_passage" and layer < 0
    if not bridge: layer = max(0, layer) if tun == "building_passage" and layer > 0 else 0
    oneway = 1 if t.get("oneway") in ("yes", "true", "1") else -1 if t.get("oneway") == "-1" else 0
    if hw in ("motorway",) and t.get("oneway") is None: oneway = 1
    lanes = num(t.get("lanes"))
    if lanes is None: lanes = {0: 3, 1: 3 if oneway else 4, 2: 2 if oneway else 4, 3: 2, 4: 2, 5: 1, 6: 2 if not oneway else 1, 7: 2}[c]
    lanes = max(1, min(8, int(lanes)))
    lw = 3.7 if c == 0 else 3.4 if c in (1, 2, 5) else 3.2 if c in (3, 4) else 2.9
    width = lanes * lw + (3.0 if c == 0 else 1.2 if c in (1, 2, 5) else .6)
    if t.get("service") == "driveway": width = min(width, 4.5)
    traffic = c <= 6 and t.get("service") != "driveway" and t.get("access") not in ("private", "no") and t.get("motor_vehicle") != "no"
    name = t.get("name") or t.get("ref") or ""
    roads.append(dict(id=w["id"], ns=ns, c=c, w=width, l=lanes, o=oneway, b=1 if bridge else 0, layer=layer, n=name, tr=1 if traffic else 0, under=under, raised=tun == "building_passage" and layer > 0))

# ---- service roads end where they would go into a building; streets get a passage through it
bgrid = defaultdict(list)
def ring(b): return list(zip(b["p"][0::2], b["p"][1::2]))
for bi, b in enumerate(blds):
    if b["m"] >= 4.4 or b["k"] == 5: continue
    pg = ring(b); xs_, zs_ = [x for x, _ in pg], [z for _, z in pg]; b["_bb"] = (min(xs_), min(zs_), max(xs_), max(zs_))
    for gx in range(int(min(xs_) // 60), int(max(xs_) // 60) + 1):
        for gz in range(int(min(zs_) // 60), int(max(zs_) // 60) + 1): bgrid[gx, gz].append(bi)
def in_building(x, z):
    for bi in bgrid.get((int(x // 60), int(z // 60)), ()):
        b = blds[bi]; q = b["_bb"]
        if q[0] <= x <= q[2] and q[1] <= z <= q[3] and inside((x, z), ring(b)): return bi
    return -1
new_id = -1; cut_roads = 0; out = []
for r in roads:
    if r["c"] != 6 or r["b"]: out.append(r); continue
    run = [r["ns"][0]] if in_building(*pos[r["ns"][0]]) < 0 else []; parts = []; hit = not run
    for a, b in zip(r["ns"], r["ns"][1:]):
        (xa, za), (xb, zb) = pos[a], pos[b]; L = math.dist(pos[a], pos[b]); k = max(1, math.ceil(L / 2)); was = bool(run)
        for j in range(1, k + 1):
            x, z = xa + (xb - xa) * j / k, za + (zb - za) * j / k; now = in_building(x, z) < 0
            if was and not now:
                hit = True; x, z = xa + (xb - xa) * (j - 1) / k, za + (zb - za) * (j - 1) / k
                if math.dist(pos[run[-1]], (x, z)) > 1: pos[new_id] = (x, z); run.append(new_id); new_id -= 1
                if len(run) > 1: parts.append(run)
                run = []
            elif now and not was:
                if j == k: run = []
                else: pos[new_id] = (x, z); run = [new_id]; new_id -= 1
            was = now
        if was: run = run + [b] if not run or run[-1] != b else run
    if len(run) > 1: parts.append(run)
    if not hit: out.append(r); continue
    cut_roads += 1
    for q in parts:
        if sum(math.dist(pos[m], pos[n]) for m, n in zip(q, q[1:])) > 7: o = dict(r); o["ns"] = q; out.append(o)
roads = out; print("service roads that ended in buildings", cut_roads)
quiet = 0
for r in roads:
    if r["c"] != 6 or not r["tr"]: continue
    off = r["w"] / 2 + .5 if r["l"] > 1 or not r["o"] else min(r["w"] / 2 + .4, 1.9); bad = False
    for a, b in zip(r["ns"], r["ns"][1:]):
        (xa, za), (xb, zb) = pos[a], pos[b]; L = math.dist(pos[a], pos[b]) or 1; dx, dz = (xb - xa) / L, (zb - za) / L
        for j in range(max(1, math.ceil(L / 2.5)) + 1):
            t = min(1, j * 2.5 / L); x, z = xa + (xb - xa) * t, za + (zb - za) * t
            if any(in_building(x + dz * o, z - dx * o) >= 0 for o in (-off, 0, off)): bad = True; break
        if bad: break
    if bad: r["tr"] = 0; quiet += 1
print("service roads too close to walls for traffic", quiet)
def half(pg, px, pz, nx_, nz_, off):      # the part of a polygon with n . (q - p) >= off
    o = []; m = len(pg)
    for i in range(m):
        a, b = pg[i], pg[(i + 1) % m]; da, db = (a[0] - px) * nx_ + (a[1] - pz) * nz_ - off, (b[0] - px) * nx_ + (b[1] - pz) * nz_ - off
        if da >= 0: o.append(a)
        if da * db < 0: t = da / (da - db); o.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    return o
passages = 0
for r in roads:
    if r["c"] > 5 or r["b"] or r["raised"]: continue
    pl = []; s_ = 0
    for a, b in zip(r["ns"], r["ns"][1:]):
        L = math.dist(pos[a], pos[b]); k = max(1, math.ceil(L / .8))
        for j in range(k): pl.append((s_ + L * j / k, pos[a][0] + (pos[b][0] - pos[a][0]) * j / k, pos[a][1] + (pos[b][1] - pos[a][1]) * j / k))
        s_ += L
    pl.append((s_, *pos[r["ns"][-1]])); i = 0
    while i < len(pl):
        dx, dz = pl[min(i + 1, len(pl) - 1)][1] - pl[max(i - 1, 0)][1], pl[min(i + 1, len(pl) - 1)][2] - pl[max(i - 1, 0)][2]; L = math.hypot(dx, dz) or 1; w2 = r["w"] / 2 - .3; bi = -1
        for off in (0, -w2, w2):
            bi = in_building(pl[i][1] + dz / L * off, pl[i][2] - dx / L * off)
            if bi >= 0: break
        if bi < 0: i += 1; continue
        # how far the road, in its whole width, stays in this building
        j = i
        while j + 1 < len(pl):
            ex, ez = pl[min(j + 2, len(pl) - 1)][1] - pl[j][1], pl[min(j + 2, len(pl) - 1)][2] - pl[j][2]; M = math.hypot(ex, ez) or 1
            if any(inside((pl[j + 1][1] + ez / M * off, pl[j + 1][2] - ex / M * off), ring(blds[bi])) for off in (0, -w2, w2)): j += 1
            else: break
        a, b = pl[max(0, i - 3)], pl[min(len(pl) - 1, j + 3)]; L = math.dist(a[1:], b[1:])
        if L < 1.5: i = j + 1; continue
        dx, dz = (b[1] - a[1]) / L, (b[2] - a[2]) / L; dev = max(abs((q[1] - a[1]) * dz - (q[2] - a[2]) * dx) for q in pl[max(0, i - 3):min(len(pl), j + 4)]); hw_ = r["w"] / 2 + .9 + min(dev, 9); B = blds[bi]; pg = ring(B); px, pz = a[1], a[2]
        mid_ = half(half(pg, px, pz, dx, dz, 0), px, pz, -dx, -dz, -L) if len(half(pg, px, pz, dx, dz, 0)) >= 3 else []
        bits = [half(pg, px, pz, -dx, -dz, 0), half(pg, px, pz, dx, dz, L)]; over = []
        if len(mid_) >= 3:
            bits += [half(mid_, px, pz, dz, -dx, hw_), half(mid_, px, pz, -dz, dx, hw_)]; over = half(mid_, px, pz, dz, -dx, -hw_); over = half(over, px, pz, -dz, dx, -hw_) if len(over) >= 3 else []
        keep = []
        for q in bits:
            if len(q) >= 3 and abs(area(q)) > 8: keep.append(q)
        passages += 1; base_ = dict(B); base_.pop("_bb", None); new_b = []
        for q in keep: o = dict(base_); o["p"] = flat(ccw(q)); o["r"] = 0 if len(keep) > 1 else base_["r"]; new_b.append(o)
        # only a real passage has something above it; a corner that stands in the street is just cut off
        centre = any(inside((q[1], q[2]), pg) for q in pl[i:j + 1])
        if centre and len(over) >= 3 and abs(area(over)) > 4 and B["h"] > 7.5: o = dict(base_); o["p"] = flat(ccw(over)); o["m"] = 5.6; o["r"] = 0; new_b.append(o)
        # the old one becomes its first piece, the others are added; all stay findable
        if not new_b: B["p"] = []; B["_bb"] = (0, 0, -1, -1)
        for n_, o in enumerate(new_b):
            if n_ == 0: B.clear(); B.update(o); k_ = bi
            else: k_ = len(blds); blds.append(o); B2 = o
            q = blds[k_]
            if q["m"] < 4.4:
                pg2 = ring(q); xs_, zs_ = [x for x, _ in pg2], [z for _, z in pg2]; q["_bb"] = (min(xs_), min(zs_), max(xs_), max(zs_))
                if n_ > 0:
                    for gx in range(int(min(xs_) // 60), int(max(xs_) // 60) + 1):
                        for gz in range(int(min(zs_) // 60), int(max(zs_) // 60) + 1): bgrid[gx, gz].append(k_)
            else: q["_bb"] = (0, 0, -1, -1)
        i = j + 1
for b in blds: b.pop("_bb", None)
blds = [b for b in blds if b["p"]]; print("passages through buildings", passages)

# ---- streets that cross on the ground without a common node get one (underpasses, forgotten crossings)
def seg_grid(cell):
    g = defaultdict(list)
    for ri, r in enumerate(roads):
        for i, (a, b) in enumerate(zip(r["ns"], r["ns"][1:])):
            (xa, za), (xb, zb) = pos[a], pos[b]
            for cx in range(int(min(xa, xb) // cell), int(max(xa, xb) // cell) + 1):
                for cz in range(int(min(za, zb) // cell), int(max(za, zb) // cell) + 1): g[cx, cz].append((ri, i))
    return g
def cut_seg(p, q, r, s):
    den = (q[0] - p[0]) * (s[1] - r[1]) - (q[1] - p[1]) * (s[0] - r[0])
    if abs(den) < 1e-9: return None
    t = ((r[0] - p[0]) * (s[1] - r[1]) - (r[1] - p[1]) * (s[0] - r[0])) / den; u = ((r[0] - p[0]) * (q[1] - p[1]) - (r[1] - p[1]) * (q[0] - p[0])) / den
    return (t, u) if 1e-6 < t < 1 - 1e-6 and 1e-6 < u < 1 - 1e-6 else None
ins = defaultdict(list); made = 0; done = set()
for l in seg_grid(50).values():
    for x in range(len(l)):
        for y in range(x + 1, len(l)):
            (ri, i), (rj, j) = l[x], l[y]
            if ri == rj or ((ri, i), (rj, j)) in done: continue
            done.add(((ri, i), (rj, j))); A, B = roads[ri], roads[rj]
            if A["layer"] != B["layer"] or A["b"] or B["b"] or A["c"] == 7 or B["c"] == 7: continue
            a0, a1, b0, b1 = A["ns"][i], A["ns"][i + 1], B["ns"][j], B["ns"][j + 1]
            if {a0, a1} & {b0, b1}: continue
            k = cut_seg(pos[a0], pos[a1], pos[b0], pos[b1])
            if not k: continue
            p = (pos[a0][0] + (pos[a1][0] - pos[a0][0]) * k[0], pos[a0][1] + (pos[a1][1] - pos[a0][1]) * k[0]); near = [n for n in (a0, a1, b0, b1) if math.dist(pos[n], p) < 2.5]
            if near:
                n = near[0]
                if n in (a0, a1): ins[rj].append((j, k[1], n))
                else: ins[ri].append((i, k[0], n))
            else: n = new_id; new_id -= 1; pos[n] = p; ins[ri].append((i, k[0], n)); ins[rj].append((j, k[1], n))
            made += 1
for ri, l in ins.items():
    for i, t, n in sorted(l, reverse=True):
        if n not in roads[ri]["ns"][max(0, i - 1):i + 3]: roads[ri]["ns"].insert(i + 1, n)
print("dropped", dict(dropped), "ways; new crossings", made)

# ---- how many road arms meet at a node (an end is one arm, a way that passes is two), and the arms themselves
arms = defaultdict(list)      # node -> [(road, index in the road, direction +1 / -1)]
for ri, r in enumerate(roads):
    for i, n in enumerate(r["ns"]):
        if i > 0: arms[n].append((ri, i, -1))
        if i < len(r["ns"]) - 1: arms[n].append((ri, i, 1))
def arm_dir(ri, i, d):
    a = pos[roads[ri]["ns"][i]]; b = pos[roads[ri]["ns"][i + d]]; L = math.dist(a, b) or 1; return ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
def turn(u, v): return math.degrees(math.acos(max(-1, min(1, u[0] * v[0] + u[1] * v[1]))))

# ------------------------------------------------------------------ heights
# Every road that leaves the ground, and everything that may follow it up, is cut into pieces of at most 6 m. The unknowns are the heights
# of the cut points. They are the smallest ones for which: a bridge clears whatever is under it, nothing is steeper than its class allows,
# level crossings are level, and roads that run into or beside each other on one level have one height. Then the bends are rounded.
SLOPE = {0: .045, 1: .06, 2: .06, 3: .065, 4: .075, 5: .075, 6: .10, 7: .08}; DECK = 1.0; FREE = 5.0; CLEAR = DECK + FREE + .75; STEP = 6.0
# superset of what can be raised: coarse, gently sloped spreading from the bridges
adj = defaultdict(list)
for r in roads:
    for a, b in zip(r["ns"], r["ns"][1:]): d = math.dist(pos[a], pos[b]); adj[a].append((b, d)); adj[b].append((a, d))
reach = {}
for r in roads:
    if r["b"] or r["raised"]:
        for n in r["ns"]: reach[n] = max(reach.get(n, 0), 9.0 * max(1, r["layer"]))
pq = [(-h, n) for n, h in reach.items()]; heapq.heapify(pq)
while pq:
    nh, n = heapq.heappop(pq); h = -nh
    if h < reach.get(n, 0) - 1e-6: continue
    for m, d in adj[n]:
        k = h - .04 * d
        if k > reach.get(m, 0) + 1e-3: reach[m] = k; heapq.heappush(pq, (-k, m))
class Pt:
    __slots__ = ("x", "z", "h", "nb", "ups", "kids", "par", "node", "pin", "rep", "ext")
    def __init__(s, x, z, node=None): s.x, s.z, s.h, s.nb, s.ups, s.kids, s.par, s.node, s.pin, s.rep, s.ext = x, z, 0.0, [], [], [], None, node, False, None, 0.0
def R(p):
    while p.rep is not None: p = p.rep
    return p
npt = {}; line = {}      # node -> point; road -> [points], and how many pieces each segment has
def node_pt(n):
    if n not in npt: npt[n] = Pt(pos[n][0], pos[n][1], n)
    return npt[n]
# the roads that can be raised, and those that run close beside one of them
cand = {ri for ri, r in enumerate(roads) if not (r["c"] == 7 and not r["b"]) and any(reach.get(n, 0) > 0 for n in r["ns"])}; cg = defaultdict(list)
for ri in cand:
    r = roads[ri]
    for a, b in zip(r["ns"], r["ns"][1:]):
        if reach.get(a, 0) <= 0 and reach.get(b, 0) <= 0: continue
        (xa, za), (xb, zb) = pos[a], pos[b]
        for cx in range(int((min(xa, xb) - 20) // 40), int((max(xa, xb) + 20) // 40) + 1):
            for cz in range(int((min(za, zb) - 20) // 40), int((max(za, zb) + 20) // 40) + 1): cg[cx, cz].append((ri, xa, za, xb, zb))
beside = set(); fine = defaultdict(set)      # road -> segments that need short pieces
for ri, r in enumerate(roads):
    if r["c"] > 5: continue
    for i, (a, b) in enumerate(zip(r["ns"], r["ns"][1:])):
        (xa, za), (xb, zb) = pos[a], pos[b]; L = math.dist(pos[a], pos[b]); m = max(1, math.ceil(L / 8)); hit = False
        for j in range(m + 1):
            x, z = xa + (xb - xa) * j / m, za + (zb - za) * j / m
            for rj, ua, wa, ub, wb in cg.get((int(x // 40), int(z // 40)), ()):
                if rj == ri: continue
                dx, dz = ub - ua, wb - wa; L2 = dx * dx + dz * dz or 1e-9; t = max(0, min(1, ((x - ua) * dx + (z - wa) * dz) / L2))
                if math.hypot(ua + dx * t - x, wa + dz * t - z) < (r["w"] + roads[rj]["w"]) / 2 + 2: hit = True; break
            if hit: break
        if hit: beside.add(ri); fine[ri].add(i)
for ri, r in enumerate(roads):
    if ri not in cand and ri not in beside: continue
    pts = []; ks = []
    for a, b in zip(r["ns"], r["ns"][1:]):
        pts.append(node_pt(a)); (xa, za), (xb, zb) = pos[a], pos[b]; k = max(1, math.ceil(math.dist(pos[a], pos[b]) / STEP)) if reach.get(a, 0) > 0 or reach.get(b, 0) > 0 or len(ks) in fine[ri] else 1; ks.append(k)
        for j in range(1, k):
            q = Pt(xa + (xb - xa) * j / k, za + (zb - za) * j / k); q.pin = reach.get(a, 0) <= 0 and reach.get(b, 0) <= 0; pts.append(q)
    pts.append(node_pt(r["ns"][-1])); line[ri] = (pts, ks); r["hw"] = r["w"] / 2
print("roads that may be raised", len(line), "points", sum(len(p) for p, _ in line.values()))
# points of nodes out of reach stay on the ground
for n, p in npt.items():
    if reach.get(n, 0) <= 0: p.pin = True
# level crossings: within the crossing the arms are level (not where roads merge at a small angle)
def along(ri, i, d):      # the points of a road from its node i on, in direction d
    pts, ks = line[ri]; j = sum(ks[:i]); return pts[j::1] if d > 0 else pts[j::-1]
joined = 0
for n, A in arms.items():
    if n not in npt or len(A) < 3: continue
    A = [a for a in A if a[0] in line and roads[a[0]]["c"] <= 6]
    if len(A) < 3: continue
    dirs = [arm_dir(*a) for a in A]; big = 0
    for x in range(len(A)):
        for y in range(len(A)):
            g = turn(dirs[x], dirs[y])
            if x != y and 40 < g < 140: big = max(big, min(roads[A[x][0]]["w"], 18) / 2)
    if big <= 0: continue
    top = min(roads[a[0]]["c"] for a in A)
    for (ri, i, d) in A:
        if roads[ri]["c"] != top: continue      # the others follow its surface (below)
        rad = big + (1.5 if roads[ri]["c"] <= 5 else 0); pl = along(ri, i, d); s = 0; room = 0
        for p, q in zip(pl, pl[1:]):
            room += math.hypot(q.x - p.x, q.z - p.z)
            if q.node is not None and len(arms[q.node]) >= 3: break
        rad = min(rad, room * .3)
        for p, q in zip(pl, pl[1:]):
            s += math.hypot(q.x - p.x, q.z - p.z)
            if s > rad or (q.node is not None and len(arms[q.node]) >= 3): break
            a, b = R(q), R(npt[n])
            if a is not b: a.rep = b; b.pin = b.pin or a.pin; joined += 1
# the neighbours along the roads, with the steepest allowed slope
for ri, (pts, ks) in line.items():
    g = SLOPE[roads[ri]["c"]]
    for p, q in zip(pts, pts[1:]):
        a, b = R(p), R(q)
        if a is not b: d = max(.2, math.hypot(q.x - p.x, q.z - p.z)); a.nb.append((b, g * d)); b.nb.append((a, g * d))
# where things are: a grid over the cut segments
CELL = 24; sg = defaultdict(list)
for ri, (pts, ks) in line.items():
    hw = roads[ri]["w"] / 2 + 14
    for i, (p, q) in enumerate(zip(pts, pts[1:])):
        for cx in range(int((min(p.x, q.x) - hw) // CELL), int((max(p.x, q.x) + hw) // CELL) + 1):
            for cz in range(int((min(p.z, q.z) - hw) // CELL), int((max(p.z, q.z) + hw) // CELL) + 1): sg[cx, cz].append((ri, i))
def near(x, z, ri, own=False):      # (distance, road, segment, position 0..1) of every other road around a point, nearest segment of each road
    best = {}
    for rj, i in sg.get((int(x // CELL), int(z // CELL)), ()):
        if rj == ri and not own: continue
        pts = line[rj][0]; p, q = pts[i], pts[i + 1]; dx, dz = q.x - p.x, q.z - p.z; L2 = dx * dx + dz * dz or 1e-9; t = max(0, min(1, ((x - p.x) * dx + (z - p.z) * dz) / L2)); d = math.hypot(p.x + dx * t - x, p.z + dz * t - z)
        if d < roads[rj]["w"] / 2 + 14 and (rj not in best or d < best[rj][0]): best[rj] = (d, rj, i, t)
    return best.values()
def rank(ri): r = roads[ri]; return (r["c"], -r["w"], ri)
def set_par(p, rj, i, t):      # this point takes its height from that road
    a = R(p); pts = line[rj][0]; u, v = R(pts[i]), R(pts[i + 1])
    if a.pin or a.par is not None or a is u or a is v: return False
    for k in (u, v):      # no circles
        seen = set(); st = [k]
        while st:
            x = st.pop()
            if x is a: return False
            if id(x) in seen: continue
            seen.add(id(x))
            if x.par: st += [R(x.par[0]), R(x.par[1])]
    a.par = (u, v, t); u.kids.append(a); v.kids.append(a); return True
# (1) merging and parting roads: walk along both from the common node as long as their surfaces overlap
conf = 0
def walk(ri, i, d, maxs=420):      # points of the branch, over way ends that only continue
    out = []; s = 0; seen = set()
    while True:
        pl = along(ri, i, d); k = 0
        for p, q in zip(pl, pl[1:]):
            s += math.hypot(q.x - p.x, q.z - p.z); out.append((q, ri, s))
            if s > maxs: return out
        n = pl[-1].node; nx = [a for a in arms[n] if a[0] in line and not (a[0] == ri) and roads[a[0]]["c"] <= 5]
        if not nx or (ri, d) in seen: return out
        seen.add((ri, d)); last = arm_dir(ri, 0 if d < 0 else len(roads[ri]["ns"]) - 1, -d); back = (-last[0], -last[1]); nx.sort(key=lambda a: turn(back, arm_dir(*a)) + (0 if roads[a[0]]["c"] == roads[ri]["c"] else 15))
        if turn(back, arm_dir(*nx[0])) > 35: return out
        ri, i, d = nx[0]
for n, A in arms.items():
    if n not in npt or len(A) < 3: continue
    A = [a for a in A if a[0] in line and roads[a[0]]["c"] <= 6]
    for x in range(len(A)):
        for y in range(len(A)):
            if x == y or rank(A[x][0]) >= rank(A[y][0]) or turn(arm_dir(*A[x]), arm_dir(*A[y])) > 40: continue
            main = walk(*A[x]); side = walk(*A[y]); mr = {r for _, r, _ in main}; miss = 0
            for p, rj, s in side:
                hit = [k for k in near(p.x, p.z, rj) if k[1] in mr and roads[k[1]]["layer"] == roads[rj]["layer"] or k[1] in mr and s < 60]
                hit = [k for k in hit if k[0] < roads[k[1]]["w"] / 2 + .8]      # until its middle has left the other road
                if not hit: miss += 1
                else:
                    k = min(hit); conf += set_par(p, k[1], k[2], k[3]); miss = 0
                if miss > 2: break
# where a lesser road comes to a greater one at any angle, its last metres lie on that road's surface
for n, A in arms.items():
    if n not in npt or len(A) < 3: continue
    A = [a for a in A if a[0] in line and roads[a[0]]["c"] <= 6]
    for (ri, i, d) in A:
        up = {a[0] for a in A if a[0] != ri and (roads[a[0]]["c"], -roads[a[0]]["w"]) < (roads[ri]["c"], -roads[ri]["w"]) and roads[a[0]]["c"] != 5 or a[0] != ri and roads[a[0]]["c"] < roads[ri]["c"]}
        if not up: continue
        pl = along(ri, i, d); s_ = 0
        for p, q in zip(pl, pl[1:]):
            s_ += math.hypot(q.x - p.x, q.z - p.z)
            if s_ > 34: break
            hit = [k for k in near(q.x, q.z, ri) if k[1] in up and k[0] < roads[k[1]]["w"] / 2 + .5]
            if not hit: break
            k = min(hit); conf += set_par(q, k[1], k[2], k[3])
print("points that follow another road", conf, "level crossing points", joined)
# (2) whatever passes over something else has to clear it
pairs = []; same = []
def overlap_pairs():
    for ri, (pts, ks) in line.items():
        r = roads[ri]
        for p in pts:
            for d, rj, i, t in near(p.x, p.z, ri):
                o = roads[rj]
                if d > (r["w"] + o["w"]) / 2 + .4 or o["layer"] >= r["layer"] and not (o["layer"] == r["layer"]): continue
                yield ri, p, rj, i, t, d
shared = defaultdict(set)
for ri, r in enumerate(roads):
    for n in r["ns"]: shared[n].add(ri)
def linked(ri, rj, x, z, far=70):      # have the two roads a common node near here
    for n in set(roads[ri]["ns"]) & set(roads[rj]["ns"]):
        if math.hypot(pos[n][0] - x, pos[n][1] - z) < far: return True
    return False
for ri, p, rj, i, t, d in overlap_pairs():
    r, o = roads[ri], roads[rj]
    if r["layer"] > o["layer"] and (r["b"] or r["raised"]) and not linked(ri, rj, p.x, p.z, 45):
        # side by side is not above
        q = line[rj][0]; ux, uz = q[i + 1].x - q[i].x, q[i + 1].z - q[i].z; mine = line[ri][0]; k = min(range(len(mine)), key=lambda m: abs(mine[m].x - p.x) + abs(mine[m].z - p.z)); a0, a1 = mine[max(0, k - 1)], mine[min(len(mine) - 1, k + 1)]; vx, vz = a1.x - a0.x, a1.z - a0.z
        if abs(ux * vx + uz * vz) > .94 * (math.hypot(ux, uz) * math.hypot(vx, vz) + 1e-9) and (d > 3 or R(p).par is not None): continue
        if d > max(r["w"], o["w"]) / 2 and (r["w"] + o["w"]) / 2 - d < 1.6: continue
        pairs.append((p, rj, i, t))
def way_back(a, u, limit):      # how far one can come down from a to u without breaking the slope limits
    best = {id(a): 0.0}; h = [(0.0, id(a), a)]
    while h:
        c, _, x = heapq.heappop(h)
        if c > best[id(x)]: continue
        if x is u: return c
        if c > limit: return None
        for b, dh in list(x.nb) + [(b, 0) for b in x.kids] + ([(x.par[0], 0), (x.par[1], 0)] if x.par else []):
            k = c + dh
            if k < best.get(id(b), 1e9): best[id(b)] = k; heapq.heappush(h, (k, id(b), b))
    return None
kept = []; tight = Counter()
for p, rj, i, t in pairs:
    pts = line[rj][0]; a = R(p); u, v = R(pts[i]), R(pts[i + 1])
    if a is u or a is v: continue
    f = way_back(a, u, CLEAR * 1.02); k = CLEAR if f is None else f * .96
    if f is not None and f < 2.2: tight["joined"] += 1; continue
    if k < CLEAR: tight["short ramp"] += 1
    c = [k]; u.ups.append((a, c)); v.ups.append((a, c)); kept.append((p, rj, i, t, c))
print("pairs", dict(tight)); pairs = kept
print("points above another road", len(pairs))
# roads at zero that are not in `line` at all pass below too
low = defaultdict(list)
for ri, r in enumerate(roads):
    if r["c"] == 7 or ri in line and False: continue
    for i, (a, b) in enumerate(zip(r["ns"], r["ns"][1:])):
        (xa, za), (xb, zb) = pos[a], pos[b]
        for cx in range(int((min(xa, xb) - 12) // 40), int((max(xa, xb) + 12) // 40) + 1):
            for cz in range(int((min(za, zb) - 12) // 40), int((max(za, zb) + 12) // 40) + 1): low[cx, cz].append((ri, xa, za, xb, zb))
ground = 0
for ri, (pts, ks) in line.items():
    r = roads[ri]
    if not (r["b"] or r["raised"]): continue
    for p in pts:
        for rj, xa, za, xb, zb in low.get((int(p.x // 40), int(p.z // 40)), ()):
            if rj == ri or rj in line or roads[rj]["layer"] >= r["layer"]: continue
            dx, dz = xb - xa, zb - za; L2 = dx * dx + dz * dz or 1e-9; t = max(0, min(1, ((p.x - xa) * dx + (p.z - za) * dz) / L2)); d = math.hypot(xa + dx * t - p.x, za + dz * t - p.z)
            if d < (r["w"] + roads[rj]["w"]) / 2 + .4 and not linked(ri, rj, p.x, p.z, 45): a = R(p); a.ext = max(a.ext, CLEAR); ground += 1
        if r["raised"]: a = R(p); a.ext = max(a.ext, CLEAR)
print("points above a road on the ground", ground)
allp = []; sid = set()
for pts, ks in line.values():
    for p in pts:
        a = R(p)
        if id(a) not in sid: sid.add(id(a)); allp.append(a)
import collections
def solve(cap=30.0):
    for a in allp:
        a.h = max(0 if a.pin else a.ext, 0)
    for p, rj, i, t, c in pairs:
        a = R(p)
        if not a.pin: a.h = max(a.h, c[0])
    q = collections.deque(a for a in allp if a.h > 0); inq = set(id(a) for a in q); n = 0; over = 0
    def lift(a, v):
        nonlocal over
        if a.pin: return
        if v > cap: over += 1; v = cap
        if v > a.h + .004:
            a.h = v
            if id(a) not in inq: inq.add(id(a)); q.append(a)
    while q:
        a = q.popleft(); inq.discard(id(a)); n += 1
        if n > 6000000: print("gave up"); break
        h = a.h
        for b, dh in a.nb: lift(b, h - dh)
        for b, k in a.ups: lift(b, h + k[0])
        for b in a.kids:
            u, v, t = b.par; lift(b, u.h + (v.h - u.h) * t)
        if a.par:
            u, v, t = a.par; k = u.h + (v.h - u.h) * t
            if h > k + .004: lift(u, h); lift(v, h)
    return n, over
def solve_all():
    rounds = 0
    while True:
        n, over = solve(24); rounds += 1
        if not over or rounds > 40: return rounds, n, over
        # roads that push each other up without end (a short loop between two levels): they get less room between them
        hot = 0
        for p, rj, i, t, c in pairs:
            u = R(line[rj][0][i])
            if R(p).h >= 23.9 and u.h > 12 and c[0] > 0: c[0] *= .75; hot += 1
        if hot == 0:
            for a in allp:
                if a.h >= 23.9 and a.ext > 0: a.ext *= .9
t0 = time.time(); freed = 0
for turn_ in range(60):
    rounds, n, over = solve_all(); bad = 0
    for a in allp:
        if a.par is None: continue
        u, v, t = a.par
        if a.h > u.h + (v.h - u.h) * t + .1 or any(abs(a.h - b.h) > dh * 1.25 + .12 for b, dh in a.nb): a.par = None; u.kids = [k for k in u.kids if k is not a]; v.kids = [k for k in v.kids if k is not a]; bad += 1
    freed += bad
    if not bad: break
print("points let go", freed, "in", turn_ + 1, "turns")
print("solved in", rounds, "rounds,", n, "steps, over the limit", over, "highest", "%.1f" % max(a.h for a in allp), "%.1f s" % (time.time() - t0)); print("pairs with less room than wanted", sum(1 for x in pairs if x[4][0] < CLEAR - .01), "of", len(pairs), "heights", sorted(Counter(int(a.h) for a in allp).items()))

# ---- round the bends of the profile: heights follow the mean of their neighbours, as long as bridges keep their room
def Hat(rj, i, t): pts = line[rj][0]; u, v = R(pts[i]), R(pts[i + 1]); return u.h + (v.h - u.h) * t
raised = [a for a in allp if a.h > .02]; soft = set(id(a) for a in raised)
for _ in range(3):      # and the first metres on the ground
    for a in allp:
        if id(a) not in soft and not a.pin and a.par is None and (a.node is None or len(arms[a.node]) < 3) and any(id(b) in soft for b, d in a.nb): soft.add(id(a))
    raised = [a for a in allp if id(a) in soft]
base = {id(a): a.h for a in allp}
free = [a for a in raised if a.par is None and not a.pin and a.nb]; foll = [a for a in allp if a.par is not None]
def follow():
    for _ in range(4):
        for a in foll: u, v, t = a.par; a.h = u.h + (v.h - u.h) * t
for it in range(10):
    new = []
    for a in free:
        w = [1 / max(.02, d) for b, d in a.nb]; m = sum(b.h * k for (b, d), k in zip(a.nb, w)) / sum(w); new.append(a.h + .5 * (m - a.h))
    for a, v in zip(free, new): a.h = max(0.0, v)
    follow()
    # bridges that have sunk too low are lifted again (the last round leaves them where they are)
    if it < 9:
        for p, rj, i, t, c in pairs:
            a = R(p); need = Hat(rj, i, t) + min(c[0], CLEAR - .45)
            if a.h < need and a.par is None and not a.pin: a.h = need
        for a in free:
            if a.ext > 0: a.h = max(a.h, a.ext - .45)
for a in foll:
    if a.par[0].h < .03 and a.par[1].h < .03: a.h = 0.0
# ---- what came out
gap = sorted((R(p).h - Hat(rj, i, t), p.x, p.z, rj) for p, rj, i, t, c in pairs); print("room between two levels: least %.1f m," % gap[0][0], "under 5.9 m (4.9 m free):", sum(1 for g in gap if g[0] < 5.9), "of", len(gap)); seenp = set()
for g, x, z, rj in gap:
    k = (int(x // 80), int(z // 80))
    if g > 5.9 or k in seenp: continue
    seenp.add(k); print("   %.1f at %.0f,%.0f over %s %d (layer %d)" % (g, x, z, roads[rj]["n"] or "-", roads[rj]["id"], roads[rj]["layer"]))
steep = []
for ri, (pts, ks) in line.items():
    for p, q in zip(pts, pts[1:]):
        d = math.hypot(q.x - p.x, q.z - p.z)
        if d > 1.5: steep.append((abs(R(q).h - R(p).h) / d, p.x, p.z, ri))
steep.sort(reverse=True); print("steepest", ["%.3f at %.0f,%.0f c%d %s" % (g, x, z, roads[ri]["c"], roads[ri]["id"]) for g, x, z, ri in steep[:12]], "over 9 %:", sum(1 for g in steep if g[0] > .09))

# ---- roads side by side that are wider than the room between them: both give way, down to what their lanes need
def dirs_of(ri):
    pts = line[ri][0]; out = []
    for i in range(len(pts)):
        a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]; L = math.hypot(b.x - a.x, b.z - a.z) or 1; out.append(((b.x - a.x) / L, (b.z - a.z) / L))
    return out
D = {ri: dirs_of(ri) for ri in line}; CUT = {ri: [[0.0] * len(pts), [0.0] * len(pts)] for ri, (pts, ks) in line.items()}
def spare(r): return max(.1, r["w"] - (r["l"] * (3.35 if r["c"] == 0 else 3.0) + .6))
side_by_side = 0
for ri, (pts, ks) in line.items():
    A = roads[ri]
    if A["c"] > 5: continue
    for m, p in enumerate(pts):
        ha = R(p).h
        for d, rj, i, t in near(p.x, p.z, ri):
            B = roads[rj]; o = (A["w"] + B["w"]) / 2 - d
            if o < .05 or B["c"] > 5 or d < 1: continue
            q = line[rj][0]; u, v = q[i], q[i + 1]; L = math.hypot(v.x - u.x, v.z - u.z) or 1; dx, dz = (v.x - u.x) / L, (v.z - u.z) / L; c = abs(dx * D[ri][m][0] + dz * D[ri][m][1])
            if c < .9: continue
            hb = Hat(rj, i, t)
            if abs(ha - hb) > 4.4 or abs(ha - hb) < .25 and (o > .7 * min(A["w"], B["w"]) or linked(ri, rj, p.x, p.z, 160)): continue
            if o > .95 * min(A["w"], B["w"]): continue
            sa, sb = spare(A), spare(B); mine = o * sa / (sa + sb) if sa + sb >= o else sa + (o - sa - sb) * A["w"] / (A["w"] + B["w"])
            sx, sz = u.x + (v.x - u.x) * t - p.x, u.z + (v.z - u.z) * t - p.z; right = sx * D[ri][m][1] - sz * D[ri][m][0] > 0; k = 1 if right else 0
            CUT[ri][k][m] = max(CUT[ri][k][m], min(mine + .04, A["w"] * .42)); side_by_side += 1
for ri, (pts, ks) in line.items():
    for k in (0, 1):
        c = CUT[ri][k]
        if not any(c): continue
        for m in range(1, len(pts)): c[m] = max(c[m], c[m - 1] - math.hypot(pts[m].x - pts[m - 1].x, pts[m].z - pts[m - 1].z) / 15)
        for m in range(len(pts) - 2, -1, -1): c[m] = max(c[m], c[m + 1] - math.hypot(pts[m].x - pts[m + 1].x, pts[m].z - pts[m + 1].z) / 15)
print("places where roads side by side give way", side_by_side, "roads", sum(1 for c in CUT.values() if any(c[0]) or any(c[1])))

used = {}; NX, NZ, NY, NDEG = [], [], [], []
def nid(n):
    if n not in used:
        used[n] = len(NX); x, z = pos[n]; NX.append(r1(x)); NZ.append(r1(z)); NY.append(round(R(npt[n]).h, 2) if n in npt else 0); NDEG.append(min(len(arms[n]), 9))
    return used[n]
out_roads = []
for ri, r in enumerate(roads):
    o = dict(p=[nid(n) for n in r["ns"]], c=r["c"], w=round(r["w"], 1), l=r["l"], o=r["o"], b=r["b"], n=r["n"], tr=r["tr"])
    if ri in line:
        pts, ks = line[ri]; hh = [round(R(p).h, 2) for p in pts]
        if max(hh) > .02: o["k"] = ks; o["y"] = hh
        if any(CUT[ri][0]) or any(CUT[ri][1]):
            if "k" not in o: o["k"] = ks; o["y"] = hh
            o["e"] = [round(v, 2) for v in CUT[ri][0]] + [round(v, 2) for v in CUT[ri][1]]
    out_roads.append(o)
print("roads with a profile", sum(1 for o in out_roads if "y" in o), "with cut edges", sum(1 for o in out_roads if "e" in o))

# ------------------------------------------------------------------ areas
q3 = load("q3"); areas = []
for e in q3:
    t = e.get("tags", {})
    k = None
    if t.get("amenity") == "parking": k = 0
    elif t.get("leisure") == "swimming_pool": k = 3
    elif t.get("natural") == "water" or "water" in t or t.get("amenity") == "fountain": k = 2
    elif t.get("golf") == "bunker": k = 4
    elif t.get("landuse") == "construction": k = 5
    elif t.get("leisure") in ("park", "pitch", "golf_course", "garden", "playground") or t.get("landuse") in ("grass", "recreation_ground", "cemetery", "meadow", "village_green") or t.get("golf") in ("tee", "green", "fairway", "rough") or t.get("natural") in ("scrub", "grassland"): k = 1
    if k is None: continue
    for rg in rings(e):
        if len(rg) >= 3 and abs(area(rg)) > 6: areas.append(dict(k=k, p=flat(ccw(simplify(rg, .25)))))

# ------------------------------------------------------------------ points of interest
q4 = load("q4"); pois = []
for e in q4:
    t = e.get("tags", {})
    if "center" in e: lat, lon = e["center"]["lat"], e["center"]["lon"]
    elif "lat" in e: lat, lon = e["lat"], e["lon"]
    else: continue
    x, z = proj(lat, lon); k = None
    if t.get("amenity") == "casino": k = "casino"
    elif t.get("amenity") == "fuel": k = "fuel"
    elif t.get("shop") in ("convenience", "supermarket"): k = "mart"
    elif t.get("shop") in ("clothes", "department_store", "shoes"): k = "clothes"
    elif t.get("shop") == "car": k = "dealer"
    elif t.get("shop") in ("car_repair", "tyres") or t.get("amenity") == "car_wash": k = "paint"
    elif t.get("attraction") == "big_wheel": k = "wheel"
    elif t.get("name") in ("Fountains of Bellagio", "Stratosphere Tower", "Las Vegas Showgirl Sign"): k = "landmark"
    if k: pois.append(dict(k=k, n=t.get("name", ""), x=r1(x), z=r1(z)))

xs = NX + [v for b in blds for v in b["p"][0::2]]; zs = NZ + [v for b in blds for v in b["p"][1::2]]
data = dict(attribution="Map data (c) OpenStreetMap contributors, ODbL", lat0=LAT0, lon0=LON0,
            minX=min(xs), maxX=max(xs), minZ=min(zs), maxZ=max(zs),
            nx=NX, nz=NZ, ny=NY, nd=NDEG, roads=out_roads, buildings=blds, areas=areas, pois=pois)
json.dump(data, open(OUT, "w"), separators=(",", ":"))
print(f"roads {len(out_roads)} nodes {len(NX)} buildings {len(blds)} (kinds {dict(stats)}) areas {len(areas)} pois {Counter(p['k'] for p in pois)}")
print(f"bounds x {data['minX']:.0f}..{data['maxX']:.0f} z {data['minZ']:.0f}..{data['maxZ']:.0f}; elevated nodes {sum(1 for y in NY if y > .3)}")
