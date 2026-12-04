using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public enum StoreKind { Mart, Clothes, Dealer, Paint, Casino, Guns }
public class StoreSpot { public StoreKind kind; public string name; public Vector3 pos; public float radius = 3.2f; public Vector3 spawn; public float spawnYaw; }
public struct DisplayCar { public CarType type; public Vector3 pos; public float yaw; }

// ---- map file (built by Tools/osm_to_game.py from OpenStreetMap; (c) OpenStreetMap contributors, ODbL)
[System.Serializable] public class MapRoad { public int[] p; public int c; public float w; public int l; public int o; public int b; public string n; public int tr; public int[] k; public float[] y, e; }      // k: pieces per segment, y: heights of all piece ends, e: how much the left and right edges are drawn in there
[System.Serializable] public class MapBuilding { public float[] p; public float h; public float m; public int r; public int k; public string n; public int id; public bool b0() => m < .6f; }
[System.Serializable] public class MapArea { public int k; public float[] p; }
[System.Serializable] public class MapPoi { public string k; public string n; public float x; public float z; }
[System.Serializable]
public class MapData
{
    public string attribution; public float lat0, lon0, minX, maxX, minZ, maxZ;
    public float[] nx; public float[] nz; public float[] ny; public int[] nd;
    public MapRoad[] roads; public MapBuilding[] buildings; public MapArea[] areas; public MapPoi[] pois;
}

// Directed road segment between two OSM nodes
public class REdge
{
    public int a, b, road, cls, lanes, rev = -1, sig = -1, phase; public Vector3 pa, pb, dir, right; public float len, laneW, baseOff, speed, halfW; public bool traffic; public string name;
    public float LaneOffset(int k) => baseOff + (Mathf.Clamp(k, 0, lanes - 1) + .5f) * laneW;
    public float[] ys;      // the height profile between the ends (evenly spaced), if it is not straight
    public Vector3 At(float t) { float f = Mathf.Clamp01(t / len); var p = Vector3.Lerp(pa, pb, f); if (ys != null) { float x = f * (ys.Length - 1); int i = Mathf.Min((int)x, ys.Length - 2); p.y = Mathf.Lerp(ys[i], ys[i + 1], x - i); } return p; }
}
public class WalkPath
{
    public Vector3[] pts; public float[] cum; public float len; public int pair = -1; public bool strip;
    public Vector3 Eval(float s, out Vector3 tan)
    {
        s = Mathf.Clamp(s, 0, len); int i = 1; while (i < pts.Length - 1 && cum[i] < s) i++;
        float seg = cum[i] - cum[i - 1], f = seg > 1e-4f ? (s - cum[i - 1]) / seg : 0;
        tan = (pts[i] - pts[i - 1]).normalized; return Vector3.Lerp(pts[i - 1], pts[i], f);
    }
}

// Real central Las Vegas (the Strip, Downtown and surroundings) generated from OpenStreetMap data.
public static partial class World
{
    public const float BX = 2922f, BZ = 5030f, CURB = .03f; public const int MapLayer = 11;
    public static readonly Color[] NEON = { Hex("ff3fa4"), Hex("38f0ff"), Hex("b44bff"), Hex("ff8a3d"), Hex("4dff9a") };
    static readonly string[] CASINO_NAMES = { "NEON PALACE", "DESERT CROWN", "LUCKY SEVEN", "JADE OASIS", "STARLIGHT", "ROYAL FLUSH", "SAPPHIRE BAY", "AURORA", "THE MONARCH", "VELVET ACE",
        "EMERALD ISLE", "GILDED ROSE", "MIDNIGHT SUN", "THE ORACLE", "GOLDEN MIRROR", "THE GRAND DUKE", "SILVER STAR", "PHARAOH'S GATE", "BLUE LAGOON", "HIGH CARD", "THE MAJESTIC", "CORAL SANDS", "DIAMOND DUNES", "THE REGENT" };
    public static MapData data; public static Transform root, colRoot;
    public static Vector3[] nodes; public static readonly List<REdge> edges = new List<REdge>(); public static List<int>[] outEdges;
    public static readonly List<WalkPath> walks = new List<WalkPath>();
    public static readonly List<StoreSpot> stores = new List<StoreSpot>();
    public static readonly List<DisplayCar> displayCars = new List<DisplayCar>();
    public static readonly List<Vector3> lampLights = new List<Vector3>();
    public static readonly List<Vector3> fuelStations = new List<Vector3>(), fuelDirs = new List<Vector3>();
    public static readonly List<Material> facadeMats = new List<Material>(), neonMats = new List<Material>(), signMats = new List<Material>();
    public static readonly List<(Material m, float k)> lampMats = new List<(Material, float)>();
    public static readonly List<LedScreen> leds = new List<LedScreen>();
    public static readonly List<Transform> jets = new List<Transform>();
    static Material farShops; public static Material bulbMat, beamMat, beaconMat, wheelNeonMat, storeGlowMat, jetMat;
    public static Renderer skyBeam; public static Transform ferris; public static Font display, body;
    public static Vector3 spawn, policeHQ, hospital, titlePos, titleLook, heroPos; public static float spawnYaw, heroYaw;
    static readonly System.Random rng = new System.Random(1127);
    public static float R() => (float)rng.NextDouble();
    public static float RR(float a, float b) => a + (b - a) * R();
    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    static int Hash(int v) { unchecked { uint h = (uint)v * 2654435761u; h ^= h >> 15; return (int)(h & 0x7fffffff); } }

    struct FuelBrand { public string name; public Color band, text; }
    static readonly FuelBrand[] FUEL = {
        new FuelBrand { name = "DESERT FUEL", band = new Color(.78f, .08f, .07f), text = new Color(1f, .82f, .25f) },
        new FuelBrand { name = "JACKPOT GAS", band = new Color(.07f, .22f, .62f), text = new Color(1f, 1f, 1f) },
        new FuelBrand { name = "OASIS", band = new Color(.08f, .45f, .22f), text = new Color(1f, .95f, .55f) },
    };
    // One entry per facade style fac0..fac26 (Tools/blender_facades.py): parapet / coping colour.
    // 0-5 masonry, 6-9 generic glass towers, 10 industrial, 11-22 modelled on the real Strip resorts.
    static readonly Color[] PARAPET = { Hex("e9d6b2"), Hex("d9a47a"), Hex("f2e8d8"), Hex("c99773"), Hex("e8cfa6"), Hex("bfa58a"),
                                        Hex("3a2a1c"), Hex("8c979e"), Hex("ece2cf"), Hex("6e5420"), Hex("a9a69c"),
                                        Hex("5a3d27"), Hex("176448"), Hex("b89440"), Hex("8a99a6"), Hex("33506f"), Hex("e4d3b8"),
                                        Hex("e9d6b9"), Hex("edeae2"), Hex("f4e8da"), Hex("2b5c94"), Hex("17181b"), Hex("efe8e2"),
                                        Hex("e7e2d8"), Hex("d2bd9a"), Hex("4c2018"), Hex("efe4cb") };
    static bool GlassStyle(int s) => (s >= 6 && s <= 9) || (s >= 11 && s <= 15) || s == 20 || s == 21 || s == 25;

    // Crown lighting of the real towers, on from dusk: Aria white, Mandalay Bay gold, Cosmopolitan blue, MGM Grand green,
    // Harrah's purple, Resorts World red, Fontainebleau blue.
    public static readonly Color[] CROWN = { new Color(.85f, .93f, 1f), new Color(1f, .7f, .28f), new Color(.32f, .45f, 1f), new Color(.2f, 1f, .45f),
                                             new Color(.72f, .3f, 1f), new Color(1f, .14f, .2f), new Color(.3f, .78f, 1f) };
    const int C_WHITE = 0, C_GOLD = 1, C_BLUE = 2, C_GREEN = 3, C_PURPLE = 4, C_RED = 5, C_CYAN = 6;
    public static readonly List<Material> crownMats = new List<Material>();

    // The real resorts: facade style and crown, matched by OSM building name first, then by distance to the tower's real
    // position. Style -2 = New York-New York's skyline of different stone towers.
    struct Resort { public string name; public float lat, lon, rad; public int style, crown; }
    static Resort N(string name, int style, int crown = -1) => new Resort { name = name, style = style, crown = crown };
    static Resort L(float lat, float lon, float rad, int style, int crown = -1) => new Resort { lat = lat, lon = lon, rad = rad, style = style, crown = crown };
    static readonly Resort[] RESORTS = {
        N("Signature at MGM", 24), N("MGM Grand", 12, C_GREEN), N("Park MGM", 23),
        N("Encore", 11), N("Wynn", 11), N("Resorts World", 25, C_RED), N("Fontainebleau", 20, C_CYAN),
        N("Palazzo", 17), N("Venetian", 17), N("Venezia", 17),
        N("Cosmopolitan", 15, C_BLUE), N("Mandalay", 9, C_GOLD), N("W Las Vegas", 9), N("Delano", 9),
        N("Waldorf", 14), N("Veer Towers", 13), N("Planet Hollywood", 8), N("Paris", 17),
        N("Augustus", 18), N("Octavius", 18), N("Palace Tower", 18), N("Forum Tower", 18), N("Caesars", 18),
        N("Luxor", 21), N("Circus Circus", 23), N("Sahara", 24), N("Circa", 6), N("Flamingo", 22), N("Harrah", 23, C_PURPLE),
        N("Bellagio", 16), N("Vdara", 14), N("Treasure Island", 19), N("Mirage", 13), N("Hard Rock", 13),
        N("Golden Nugget", 26), N("Excalibur", 23), N("New York", -2),
        L(36.1379f, -115.1595f, 70, 20, C_CYAN),   // Fontainebleau
        L(36.1296f, -115.1726f, 60, 13),           // Trump International: gold glass
        L(36.1090f, -115.1689f, 45, 15),           // Elara
        L(36.1072f, -115.1772f, 60, 14, C_WHITE),  // Aria
        L(36.1083f, -115.1766f, 50, 14, C_WHITE),  // Aria, second tower
        L(36.1095f, -115.1780f, 55, 14),           // Vdara
        L(36.1128f, -115.1766f, 75, 16),           // Bellagio
        L(36.1112f, -115.1774f, 45, 16),           // Bellagio Spa Tower
        L(36.1024f, -115.1694f, 90, 12, C_GREEN),  // MGM Grand
        L(36.1247f, -115.1720f, 75, 19),           // Treasure Island
        L(36.1213f, -115.1748f, 80, 13),           // The Mirage (now Hard Rock)
        L(36.1161f, -115.1717f, 50, 22),           // Flamingo
        L(36.1170f, -115.1716f, 40, 22),           // Flamingo, north tower
        L(36.1196f, -115.1706f, 60, 23, C_PURPLE), // Harrah's
        L(36.1140f, -115.1690f, 60, 24),           // Horseshoe
        L(36.1130f, -115.1709f, 70, 17),           // Paris
        L(36.1101f, -115.1716f, 70, 8),            // Planet Hollywood: beige tower (checked against photos)
        L(36.1362f, -115.1517f, 70, 23),           // Westgate
        L(36.1375f, -115.1562f, 120, 18),          // Turnberry Place: white with pale blue glass
        L(36.0968f, -115.1758f, 100, 21),          // Luxor towers
        L(36.0984f, -115.1748f, 40, 23),           // Excalibur
        L(36.0994f, -115.1760f, 40, 23),
        L(36.0908f, -115.1836f, 160, 21),          // Allegiant Stadium: black glass
        L(36.1023f, -115.1748f, 95, -2),           // New York-New York
    };
    static int ResortStyle(MapBuilding b, Vector3 cen, out int crown)
    {
        crown = -1; int hit = -1;
        if (!string.IsNullOrEmpty(b.n))
            for (int i = 0; i < RESORTS.Length && hit < 0; i++)
                if (RESORTS[i].name != null && b.n.IndexOf(RESORTS[i].name, System.StringComparison.OrdinalIgnoreCase) >= 0) hit = i;
        if (hit < 0)
        {
            float best = float.MaxValue, kx = Mathf.Cos(data.lat0 * Mathf.Deg2Rad) * 111320f;
            for (int i = 0; i < RESORTS.Length; i++)
            {
                var r = RESORTS[i]; if (r.name != null) continue;
                float dx = (r.lon - data.lon0) * kx - cen.x, dz = (r.lat - data.lat0) * 110540f - cen.z, dd = Mathf.Sqrt(dx * dx + dz * dz);
                if (dd < r.rad && dd < best) { best = dd; hit = i; }
            }
        }
        if (hit < 0) return -1;
        crown = RESORTS[hit].crown; int st = RESORTS[hit].style;
        return st == -2 ? new[] { 0, 2, 8, 3, 5 }[Hash(b.id) % 5] : st;
    }

    // ------------------------------------------------------------------ chunked mesh output
    static readonly Dictionary<(int, int, string), MB> chunks = new Dictionary<(int, int, string), MB>();
    static readonly Dictionary<string, (Material mat, bool collide, bool shadows, int layer)> info = new Dictionary<string, (Material, bool, bool, int)>();
    static void Reg(string key, Material m, bool collide, bool shadows, int layer = 0) => info[key] = (m, collide, shadows, layer);
    static MB Chunk(Vector3 p, string key)
    {
        var k = (Mathf.FloorToInt(p.x / 400f), Mathf.FloorToInt(p.z / 400f), key);
        if (!chunks.TryGetValue(k, out var mb)) chunks[k] = mb = new MB(); return mb;
    }
    static void Flush()
    {
        foreach (var kv in chunks)
        {
            var inf = info[kv.Key.Item3]; if (kv.Value.Count == 0) continue;
            var go = kv.Value.Build($"{kv.Key.Item3} {kv.Key.Item1},{kv.Key.Item2}", inf.mat, root, inf.shadows);
            go.layer = inf.layer;
            if (inf.collide) go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            if (kv.Key.Item3.StartsWith("fac")) facMeshes[kv.Key] = go.GetComponent<MeshFilter>().sharedMesh;
        }
        chunks.Clear(); FlushShops();
    }

    // ------------------------------------------------------------------ spatial grids
    static readonly Dictionary<long, List<int>> edgeGrid = new Dictionary<long, List<int>>(), walkGrid = new Dictionary<long, List<int>>(), bldGrid = new Dictionary<long, List<int>>();
    static long Key(int x, int z) => ((long)(x + 100000) << 32) | (uint)(z + 100000);
    static void GridAdd(Dictionary<long, List<int>> g, float cell, Vector3 p, int v)
    {
        var k = Key(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.z / cell));
        if (!g.TryGetValue(k, out var l)) g[k] = l = new List<int>();
        if (l.Count == 0 || l[l.Count - 1] != v) l.Add(v);
    }
    static readonly HashSet<int> seen = new HashSet<int>(); static readonly List<int> near = new List<int>();
    static List<int> GridNear(Dictionary<long, List<int>> g, float cell, Vector3 p, float r)
    {
        near.Clear(); seen.Clear();
        int x0 = Mathf.FloorToInt((p.x - r) / cell), x1 = Mathf.FloorToInt((p.x + r) / cell), z0 = Mathf.FloorToInt((p.z - r) / cell), z1 = Mathf.FloorToInt((p.z + r) / cell);
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                if (g.TryGetValue(Key(x, z), out var l)) foreach (var v in l) if (seen.Add(v)) near.Add(v);
        return near;
    }

    // ------------------------------------------------------------------ geometry helpers
    static Vector3 Flat(Vector3 v) { v.y = 0; return v; }
    public static bool InBounds(Vector3 p, float margin) => Mathf.Abs(p.x) < BX + margin && Mathf.Abs(p.z) < BZ + margin;
    static Vector2 UV(Vector3 p, float s = 12f) => new Vector2(p.x / s, p.z / s);
    static Vector3 Side(IList<Vector3> P, int i)
    {
        Vector3 d0 = i > 0 ? Flat(P[i] - P[i - 1]).normalized : Vector3.zero, d1 = i < P.Count - 1 ? Flat(P[i + 1] - P[i]).normalized : Vector3.zero;
        Vector3 d = d0 + d1; if (d.sqrMagnitude < 1e-6f) d = d1.sqrMagnitude > 0 ? d1 : d0; d.Normalize();
        Vector3 rt = new Vector3(d.z, 0, -d.x); float m = 1;
        if (i > 0 && i < P.Count - 1) m = 1f / Mathf.Max(.4f, Vector3.Dot(rt, new Vector3(d1.z, 0, -d1.x)));
        return rt * Mathf.Min(m, 2.5f);
    }
    static float Area(Vector2[] p) { float a = 0; for (int i = 0; i < p.Length; i++) { var q = p[(i + 1) % p.Length]; a += p[i].x * q.y - q.x * p[i].y; } return a * .5f; }
    static Vector2 Centroid(Vector2[] p) { Vector2 c = Vector2.zero; foreach (var v in p) c += v; return c / p.Length; }
    static bool InPoly(Vector2 q, Vector2[] p)
    {
        bool c = false; for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
        return c;
    }
    static Vector2 ClosestOnSeg(Vector2 q, Vector2 a, Vector2 b) { var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f)); return a + ab * t; }
    static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
    static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c) => Cross(a, b, p) >= 0 && Cross(b, c, p) >= 0 && Cross(c, a, p) >= 0;
    // ear clipping for a counter-clockwise polygon (x,z); returns index triplets
    static List<int> Triangulate(Vector2[] p)
    {
        var idx = new List<int>(p.Length); for (int i = 0; i < p.Length; i++) idx.Add(i);
        var tris = new List<int>(); int guard = 0;
        while (idx.Count > 3 && guard++ < 20000)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                if (Cross(p[a], p[b], p[c]) <= 1e-7f) continue;
                bool any = false;
                for (int j = 0; j < idx.Count; j++) { int q = idx[j]; if (q == a || q == b || q == c) continue; if (InTri(p[q], p[a], p[b], p[c])) { any = true; break; } }
                if (any) continue;
                tris.Add(a); tris.Add(b); tris.Add(c); idx.RemoveAt(i); clipped = true; break;
            }
            if (!clipped) break;
        }
        if (idx.Count >= 3) for (int i = 1; i + 1 < idx.Count; i++) { tris.Add(idx[0]); tris.Add(idx[i]); tris.Add(idx[i + 1]); }
        return tris;
    }
    static void FlatPoly(Vector2[] p, float y, MB mb, float uvs = 8f, List<int> tris = null)
    {
        tris = tris ?? Triangulate(p);
        for (int i = 0; i + 2 < tris.Count; i += 3)
        {
            Vector3 a = new Vector3(p[tris[i]].x, y, p[tris[i]].y), b = new Vector3(p[tris[i + 1]].x, y, p[tris[i + 1]].y), c = new Vector3(p[tris[i + 2]].x, y, p[tris[i + 2]].y);
            mb.TriUV(a, c, b, UV(a, uvs), UV(c, uvs), UV(b, uvs));
        }
    }
    static void Walls(Vector2[] p, float y0, float y1, MB mb, float ou, float ov, float vs = 28.8f)
    {
        float s = 0, v1 = ov + (y1 - y0) / vs;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Length]; float L = Vector2.Distance(a, b); if (L < .05f) continue;
            float u0 = ou + s / 32f, u1 = ou + (s + L) / 32f;
            mb.Quad(new Vector3(a.x, y0, a.y), new Vector3(a.x, y1, a.y), new Vector3(b.x, y1, b.y), new Vector3(b.x, y0, b.y),
                new Vector2(u0, ov), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, ov));
            s += L;
        }
    }
    static void Pyramid(Vector2[] p, float y0, float apexY, MB mb)
    {
        var c = Centroid(p); var ap = new Vector3(c.x, apexY, c.y);
        for (int i = 0; i < p.Length; i++) { var a = p[i]; var b = p[(i + 1) % p.Length]; mb.Tri(new Vector3(a.x, y0, a.y), ap, new Vector3(b.x, y0, b.y)); }
    }

    // ------------------------------------------------------------------ build
    public static void Build()
    {
        root = new GameObject("World").transform; colRoot = new GameObject("Colliders").transform; colRoot.SetParent(root);
        string path = Path.Combine(Application.streamingAssetsPath, "vegas_map.json");
        data = JsonUtility.FromJson<MapData>(File.ReadAllText(path));
        nodes = new Vector3[data.nx.Length];
        for (int i = 0; i < nodes.Length; i++) nodes[i] = new Vector3(data.nx[i], data.ny[i], data.nz[i]);
        LedScreen.displayFont = display;
        Materials(); BuildRoads(); BuildSignals(); BuildBuildings(); BuildAreas(); BuildPois(); BuildDesert(); PlaceProps(); Flush(); Spawns();
        Debug.Log($"[WORLD] roads {data.roads.Length} edges {edges.Count} walks {walks.Count} buildings {data.buildings.Length} stores {stores.Count} lamps {lampLights.Count}");
    }

    static void Materials()
    {
        bulbMat = Mats.Unlit(new Color(1f, .85f, .6f) * 1.2f); beaconMat = Mats.Unlit(new Color(3, .05f, .05f));
        beamMat = Mats.Additive(new Color(.55f, .7f, 1f, .35f)); jetMat = new Material(Game.I.mJet);
        storeGlowMat = Mats.Emissive(new Color(.15f, .14f, .12f), new Color(1.4f, 1.25f, 1f), .9f);
        // ground: photo scans at real scale (Mats.Ground); the road scan is fresh asphalt, so it is lightened to sun-bleached grey
        Material Lamp(Material m, float k) { lampMats.Add((m, k)); return m; }       // ground that street lamps light at night
        Reg("road", Lamp(Mats.Ground("asphalt_pit_lane", 12f, 2f, "macro_road", 36f, new Color(1.36f, 1.45f, 1.52f)), .75f), true, false);
        Reg("walk", Lamp(Mats.Ground("concrete_pavement_02", 4f, 1.8f, "macro_concrete", 24f, new Color(1.04f, 1.06f, 1.08f)), .30f), false, false);
        Reg("pave", Lamp(Mats.Ground("white_stucco", 6f, 2.4f, "macro_concrete", 24f, new Color(.64f, .62f, .58f)), .16f), false, false);       // plain concrete: plazas, curbs, pool decks
        Reg("deck", Lamp(Mats.Ground("white_stucco", 6f, 2.4f, "macro_concrete", 24f, new Color(.86f, .82f, .75f)), .12f), false, false);
        Reg("white", Mats.Lit(new Color(.86f, .85f, .8f), .35f), false, false);
        Reg("yellow", Mats.Lit(new Color(.85f, .62f, .15f), .35f), false, false);
        Reg("concrete", Mats.Lit(new Color(.62f, .6f, .57f), .15f), true, true);
        Reg("barrier", Mats.Lit(new Color(.72f, .7f, .66f), .2f), true, true);
        var roofA = Resources.Load<Texture2D>("Facades/roof_a"); var roofN = Resources.Load<Texture2D>("Facades/roof_n");
        Reg("roof", roofA ? Mats.LitTex(roofA, Vector2.one, roofN, .12f, .8f) : Mats.Lit(new Color(.55f, .53f, .5f), .1f), true, true);
        Reg("roofg", Mats.Ground("gravel_floor_02", 8f, 2f, "macro_concrete", 24f, new Color(.95f, .93f, .9f), .45f), true, true);
        Reg("tile", Mats.Lit(new Color(.6f, .33f, .23f), .25f), true, true);
        Reg("canopy", Mats.Lit(new Color(.86f, .85f, .8f), .2f), false, true);
        Reg("pyramid", Mats.Lit(new Color(.03f, .035f, .045f), .96f, 1f), true, true);
        // facades: textures baked by Tools/blender_facades.py (albedo, normal, parallax height, metal/smooth, night windows)
        for (int i = 0; i < PARAPET.Length; i++)
        {
            bool gl = GlassStyle(i);
            var m = Mats.FacadeTex("fac" + i, gl ? .022f : .03f, gl); facadeMats.Add(m); Reg("fac" + i, m, true, true);
            var pc = PARAPET[i];                              // masonry parapets: photographed stucco in the wall's colour (the scan itself averages .81)
            Reg("wall" + i, gl ? Mats.Lit(pc, .55f, .6f) : Mats.Ground("white_stucco", 1f, 2f, null, 0, new Color(pc.r / .81f, pc.g / .81f, pc.b / .81f)), true, true);
        }
        for (int i = 0; i < CROWN.Length; i++)
        {
            var m = Mats.Emissive(Color.Lerp(new Color(.12f, .13f, .14f), CROWN[i], .18f), Color.black, .8f, .5f);
            crownMats.Add(m); Reg("crown" + i, m, false, false);
        }
        Reg("brick", Mats.Lit(Hex("9c4e38"), .15f), true, true);
        Reg("copper", Mats.Lit(Hex("6c9e88"), .35f, .3f), true, true);
        Reg("gold", Mats.Lit(Hex("e2b44c"), .8f, 1f), true, true);
        farShops = Kit.FarShops(); for (int i = 0; i < 2; i++) { var m = farShops ? farShops : Mats.FacadeTex("shop" + i, .03f); if (!farShops || i == 0) facadeMats.Add(m); Reg("shop" + i, m, true, true); }
        Reg("cornice", Mats.Lit(new Color(.80f, .78f, .74f), .22f), true, true);
        Reg("roofbox", Mats.Lit(new Color(.60f, .61f, .62f), .38f, .45f), true, true);
        Reg("parking", Lamp(Mats.Ground("asphalt_pit_lane", 12f, 2f, "macro_road", 36f, new Color(1.62f, 1.7f, 1.78f)), .5f), false, false);
        Reg("grass", Mats.LitTex(Mats.Grass(), Vector2.one, null, .12f), false, false);
        Reg("water", Mats.Water(false), false, false);
        Reg("pool", Mats.Water(true), false, false);
        Reg("coping", Mats.Lit(new Color(.84f, .82f, .78f), .3f), true, true);
        // gas stations: three made-up brands, pump bodies, canopy light panels that glow at night
        for (int i = 0; i < FUEL.Length; i++) Reg("fuelband" + i, Mats.Emissive(FUEL[i].band, FUEL[i].band * .25f, .55f), true, true);
        Reg("pump", Mats.Lit(new Color(.86f, .87f, .88f), .45f, .1f), true, true);
        var fl = Mats.Emissive(new Color(.95f, .95f, .92f), Color.white, .6f); facadeMats.Add(fl); Reg("fuellight", fl, false, false);
        Reg("sandpit", Mats.Ground("sandy_gravel", 6f, 2.1f, "macro_sand", 70f, new Color(1.08f, 1.04f, .96f)), false, false);
        Reg("dirt", Mats.Ground("sandy_gravel", 6f, 2.1f, "macro_sand", 70f, new Color(.84f, .76f, .68f)), false, false);
        Reg("frame", Mats.Lit(new Color(.13f, .14f, .16f), .6f, .7f), true, true);
        Reg("landmark", Mats.Lit(new Color(.93f, .92f, .89f), .45f), true, true);
        Reg("bronze", Mats.Lit(new Color(.34f, .26f, .18f), .35f, .6f), true, true);
        Reg("glass", Mats.Glass(new Color(.35f, .5f, .6f, .45f)), false, false);
        Reg("dark", Mats.Lit(new Color(.08f, .08f, .09f), .5f, .6f), true, true);
        Reg("beacon", beaconMat, false, false); Reg("bulb", bulbMat, false, false); Reg("storeglow", storeGlowMat, false, false);
        for (int i = 0; i < NEON.Length; i++) { var m = Mats.Unlit(NEON[i] * 2); neonMats.Add(m); Reg("neon" + i, m, false, false); }
        Reg("m_road", Mats.Unlit(Hex("4b4e56")), false, false, MapLayer); Reg("m_major", Mats.Unlit(Hex("9a9ca4")), false, false, MapLayer);
        Reg("m_strip", Mats.Unlit(Hex("ffd27a")), false, false, MapLayer); Reg("m_free", Mats.Unlit(Hex("e0a458")), false, false, MapLayer);
        Reg("m_bld", Mats.Unlit(Hex("c2b9ab")), false, false, MapLayer); Reg("m_tall", Mats.Unlit(Hex("e3be63")), false, false, MapLayer);
        Reg("m_water", Mats.Unlit(Hex("3a8fc4")), false, false, MapLayer); Reg("m_park", Mats.Unlit(Hex("4d7f3c")), false, false, MapLayer);
        Reg("m_lot", Mats.Unlit(Hex("77736c")), false, false, MapLayer);
    }

    // ------------------------------------------------------------------ roads
    static float[] maxW;
    static readonly List<(Matrix4x4 m, bool lamp)> furniture = new List<(Matrix4x4, bool)>();
    static readonly List<Vector2> stripLine = new List<Vector2>();
    static int AddEdge(int a, int b, int ri, MapRoad r, int lanes, float laneW, float baseOff, float speed)
    {
        var e = new REdge { a = a, b = b, road = ri, cls = r.c, lanes = lanes, laneW = laneW, baseOff = baseOff, speed = speed, traffic = r.tr == 1, name = r.n, halfW = r.w / 2 };
        e.pa = nodes[a]; e.pb = nodes[b]; var d = Flat(e.pb - e.pa); e.len = d.magnitude; if (e.len < .05f) return -1;
        e.dir = d / e.len; e.right = new Vector3(e.dir.z, 0, -e.dir.x);
        int id = edges.Count; edges.Add(e); outEdges[a].Add(id);
        for (float t = 0; t < e.len; t += 15) GridAdd(edgeGrid, 40, e.pa + e.dir * t, id);
        GridAdd(edgeGrid, 40, e.pb, id);
        return id;
    }

    static float[] Cum(Vector3[] P) { var c = new float[P.Length]; for (int i = 1; i < P.Length; i++) c[i] = c[i - 1] + Vector3.Distance(Flat(P[i]), Flat(P[i - 1])); return c; }
    static bool Clear(List<(float s, float trim)> cuts, float s) { foreach (var c in cuts) if (Mathf.Abs(s - c.s) < c.trim) return false; return true; }

    static List<Vector3> Offset(List<Vector3> pts, float off) { var o = new List<Vector3>(pts.Count); for (int i = 0; i < pts.Count; i++) o.Add(pts[i] + Side(pts, i) * off); return o; }
    static List<Vector3> Trim(List<Vector3> pts, float t0, float t1)
    {
        float total = 0; for (int i = 1; i < pts.Count; i++) total += Vector3.Distance(pts[i], pts[i - 1]);
        float a = t0, b = total - t1; if (b - a < 5) return null;
        var o = new List<Vector3>(); float acc = 0;
        for (int i = 1; i < pts.Count; i++)
        {
            float L = Vector3.Distance(pts[i], pts[i - 1]); float s0 = acc, s1 = acc + L;
            if (s1 >= a && s0 <= b)
            {
                if (o.Count == 0) o.Add(Vector3.Lerp(pts[i - 1], pts[i], Mathf.Clamp01((a - s0) / Mathf.Max(L, 1e-4f))));
                o.Add(Vector3.Lerp(pts[i - 1], pts[i], Mathf.Clamp01((Mathf.Min(b, s1) - s0) / Mathf.Max(L, 1e-4f))));
            }
            acc = s1;
        }
        return o.Count >= 2 ? o : null;
    }
    static int AddWalk(List<Vector3> pts, bool strip)
    {
        var w = new WalkPath { pts = pts.ToArray(), cum = new float[pts.Count], strip = strip };
        for (int i = 1; i < pts.Count; i++) w.cum[i] = w.cum[i - 1] + Vector3.Distance(pts[i], pts[i - 1]);
        w.len = w.cum[pts.Count - 1]; int id = walks.Count; walks.Add(w);
        for (int i = 0; i < pts.Count - 1; i++) { float L = Vector3.Distance(pts[i], pts[i + 1]); for (float t = 0; t < L; t += 10) GridAdd(walkGrid, 50, Vector3.Lerp(pts[i], pts[i + 1], t / L), id); }
        GridAdd(walkGrid, 50, pts[pts.Count - 1], id);
        return id;
    }
    static void MapRibbon(MapRoad r, Vector3[] P)
    {
        if (r.c == 6 && r.l <= 1) return;
        string key = r.n != null && r.n.Contains("Las Vegas Boulevard") ? "m_strip" : r.c == 0 || r.c == 5 ? "m_free" : r.c <= 2 ? "m_major" : "m_road";
        float hw = r.w / 2 + (r.c <= 2 ? 3f : 1.5f), y = key == "m_strip" ? .45f : key == "m_free" ? .4f : key == "m_major" ? .35f : .3f;
        for (int i = 0; i < P.Length - 1; i++)
        {
            if (!InBounds(P[i], 600)) continue;
            var a = Flat(P[i]); var b = Flat(P[i + 1]); var d = (b - a); if (d.sqrMagnitude < .01f) continue; d.Normalize(); var rt = new Vector3(d.z, 0, -d.x) * hw;
            Vector3 yy = Vector3.up * y; Chunk(a, key).Quad(a - rt + yy, b - rt + yy, b + rt + yy, a + rt + yy);
        }
    }

    // ------------------------------------------------------------------ buildings
    static Vector2[][] bpoly; static float[] bh; static Vector3[] bcen;
    static void BuildBuildings()
    {
        var B = data.buildings; bpoly = new Vector2[B.Length][]; bh = new float[B.Length]; bcen = new Vector3[B.Length];
        for (int bi = 0; bi < B.Length; bi++)
        {
            var b = B[bi]; int n = b.p.Length / 2; if (n < 3) continue;
            if (b.k == 1 && b.h > 20f) b.k = 0;      // tall, small footprints (the New York-New York skyline) are towers, not houses
            var poly = new Vector2[n]; for (int i = 0; i < n; i++) poly[i] = new Vector2(b.p[2 * i], b.p[2 * i + 1]);
            var c2 = Centroid(poly); var cen = new Vector3(c2.x, 0, c2.y); if (!InBounds(cen, 300)) continue;
            bpoly[bi] = poly; bh[bi] = b.h; bcen[bi] = cen;
            float minx = float.MaxValue, maxx = float.MinValue, minz = float.MaxValue, maxz = float.MinValue;
            foreach (var v in poly) { minx = Mathf.Min(minx, v.x); maxx = Mathf.Max(maxx, v.x); minz = Mathf.Min(minz, v.y); maxz = Mathf.Max(maxz, v.y); }
            for (float x = minx; x <= maxx + 79; x += 80) for (float z = minz; z <= maxz + 79; z += 80) GridAdd(bldGrid, 80, new Vector3(Mathf.Min(x, maxx), 0, Mathf.Min(z, maxz)), bi);
            float area = Mathf.Abs(Area(poly));
            MapPolyShape(poly, b.h > 40 ? "m_tall" : "m_bld", cen, b.h > 40 ? .6f : .5f);
            if (b.k == 5) { Eiffel(poly, b.h); continue; }
            if (b.k == 3) { var cm = Chunk(cen, "canopy"); FlatPoly(poly, b.h, cm); var tris = Triangulate(poly); for (int i = 0; i + 2 < tris.Count; i += 3) { Vector3 A = new Vector3(poly[tris[i]].x, b.m, poly[tris[i]].y), Bv = new Vector3(poly[tris[i + 1]].x, b.m, poly[tris[i + 1]].y), C = new Vector3(poly[tris[i + 2]].x, b.m, poly[tris[i + 2]].y); cm.Tri(A, Bv, C); } Walls(poly, b.m, b.h, cm, 0, 0); continue; }
            if (b.k != 1 && b.b0() && area > 140 && InBounds(cen, 0)) FlatPoly(Offset(poly, 4.5f), .006f, Chunk(cen, "pave"), 6);      // paved apron around the building
            if (b.n == "Sphere") { BuildSphere(poly, b.h, cen); continue; }
            if (b.n == "The Campanile") { Campanile(poly, b.h, cen); continue; }
            int style = b.k == 2 ? 6 + Hash(b.id) % 4 : b.k == 4 ? 10 : Hash(b.id) % 6, crown = -1;
            if (b.h > 30f && b.k != 4) { int rs = ResortStyle(b, cen, out crown); if (rs >= 0) style = rs; }
            float wallTop = b.h, roofH = 0;
            if (b.r == 1) wallTop = b.m;
            else if (b.k == 1) roofH = Mathf.Clamp(Mathf.Sqrt(area) * .2f, .8f, 2.3f);
            else if (b.r == 2) { roofH = Mathf.Min(b.h - b.m - 1, Mathf.Sqrt(area) * .3f); wallTop = b.h - roofH; }
            float ou = rng.Next(2048) / 8f, ov = b.k == 2 ? rng.Next(8) / 8f : 0;
            bool shop = b.m < .5f && wallTop - b.m > 6f && ((b.k == 0 && area > 60) || b.k == 2);
            float baseTop = b.m;
            if (shop) { baseTop = b.m + 4.5f; ShopBand(bi, poly, b.m, baseTop, b.k == 2 ? "shop1" : "shop0", style, cen, ou); }
            if (wallTop - baseTop > .2f) BuildingWalls(bi, poly, baseTop, wallTop, style, cen, ou, ov);
            if (b.r == 1) Pyramid(poly, b.m, b.h, Chunk(cen, "pyramid"));
            else if (roofH > 0) Pyramid(poly, wallTop, wallTop + roofH, Chunk(cen, b.k == 1 ? "tile" : "roof"));
            else
            {
                FlatPoly(poly, b.h, Chunk(cen, b.k != 2 && Hash(b.id) % 5 < 2 ? "roofg" : "roof"));      // membrane or gravel ballast
                if (b.k != 1 && b.h - b.m > 4f && area > 30) { Parapet(poly, b.h, style, cen, area); RoofStuff(poly, b.h, cen, area, b.id); }
                if (crown >= 0 && b.h > 40f) Crown(poly, b.h, crown, cen);
            }
            if (b.n == "Stratosphere Tower") StratPod(cen, b.h);
            if (b.r == 1 && b.h > 50 && !skyBeam)
            {
                var beam = new MB(); beam.Cyl(cen + Vector3.up * b.h, 1.4f, 2.4f, 3000, 12, false);
                skyBeam = beam.Build("Sky Beam", beamMat, root, false).GetComponent<Renderer>();
            }
        }
    }
    // Nearest water area of a kind (2 lake, 3 pool): closest shore point and the area's centre.
    public static bool NearestArea(int kind, Vector3 at, float maxDist, out Vector3 shore, out Vector3 centre)
    {
        shore = centre = Vector3.zero; float best = maxDist; var q = new Vector2(at.x, at.z);
        foreach (var a in data.areas)
        {
            if (a.k != kind) continue; int n = a.p.Length / 2; if (n < 3) continue;
            var poly = new Vector2[n]; for (int i = 0; i < n; i++) poly[i] = new Vector2(a.p[2 * i], a.p[2 * i + 1]);
            if (Mathf.Abs(Area(poly)) < (kind == 2 ? 3000 : 60)) continue;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = poly[i], p1 = poly[(i + 1) % n], ab = p1 - p0; float L2 = ab.sqrMagnitude; if (L2 < 1e-4f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(q - p0, ab) / L2); var c = p0 + ab * t; float d = Vector2.Distance(q, c);
                if (d < best) { best = d; shore = new Vector3(c.x, 0, c.y); var cc = Centroid(poly); centre = new Vector3(cc.x, 0, cc.y); }
            }
        }
        return best < maxDist;
    }
    // Closest long building wall to a point (used for camera shots): point on the wall, outward normal, height.
    public static bool NearestWall(Vector3 at, float maxDist, float minH, out Vector3 point, out Vector3 normal, out float height)
    {
        point = normal = Vector3.zero; height = 0; float best = maxDist; var q = new Vector2(at.x, at.z);
        for (int bi = 0; bi < bpoly.Length; bi++)
        {
            var p = bpoly[bi]; if (p == null || bh[bi] < minH) continue;
            if ((bcen[bi] - at).sqrMagnitude > (maxDist + 200) * (maxDist + 200)) continue;
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Length], ab = b - a; float L = ab.magnitude; if (L < 14) continue;
                float t = Mathf.Clamp(Vector2.Dot(q - a, ab) / (L * L), .3f, .7f); Vector2 c = a + ab * t; float d = Vector2.Distance(q, c);
                if (d < best) { best = d; point = new Vector3(c.x, 0, c.y); var n = new Vector2(ab.y, -ab.x) / L; normal = new Vector3(n.x, 0, n.y); height = bh[bi]; }
            }
        }
        return best < maxDist;
    }
    // Stone coping around pools and lakes (water sits a few cm below it); big lakes get a balustrade.
    static void WaterEdge(Vector2[] poly, bool pool, Vector3 cen)
    {
        var p = poly; float area = Area(p);
        if (area < 0) { p = (Vector2[])poly.Clone(); System.Array.Reverse(p); area = -area; }
        var mb = Chunk(cen, pool ? "coping" : "cornice");
        float w = pool ? .45f : .6f, top = pool ? .14f : .3f, water = pool ? .07f : .06f;
        var outr = Offset(p, w); int n = p.Length;
        Vector3 A(Vector2 v, float y) => new Vector3(v.x, y, v.y);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; if ((p[j] - p[i]).sqrMagnitude < .0025f) continue;
            mb.Quad(A(outr[i], top), A(p[i], top), A(p[j], top), A(outr[j], top));
            mb.Quad(A(outr[i], 0), A(outr[i], top), A(outr[j], top), A(outr[j], 0));
            mb.Quad(A(p[j], water - .03f), A(p[j], top), A(p[i], top), A(p[i], water - .03f));
        }
        if (pool || area < 4000) return;
        var rail = Offset(p, w * .5f); float acc = 0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; var a = rail[i]; var b = rail[j]; float L = Vector2.Distance(a, b); if (L < .05f) continue;
            var d = (b - a) / L; var mid = (a + b) / 2; var rot = Quaternion.LookRotation(new Vector3(d.x, 0, d.y));
            mb.BoxR(new Vector3(mid.x, top + .86f, mid.y), new Vector3(.28f, .12f, L + .05f), rot);
            mb.BoxR(new Vector3(mid.x, top + .06f, mid.y), new Vector3(.32f, .12f, L + .05f), rot);
            for (float s = (.45f - acc % .45f); s < L; s += .45f)
            {
                var q = a + d * s; mb.BoxR(new Vector3(q.x, top + .46f, q.y), new Vector3(.11f, .68f, .11f), rot);
            }
            acc += L;
        }
    }
    static Vector2[] Reversed(Vector2[] p) { var q = (Vector2[])p.Clone(); System.Array.Reverse(q); return q; }
    // Miter-offset of a CCW footprint: d > 0 grows it, d < 0 shrinks it.
    static Vector2[] Offset(Vector2[] p, float d)
    {
        int n = p.Length; var o = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n];
            Vector2 d0 = (b - a).normalized, d1 = (c - b).normalized;
            Vector2 n0 = new Vector2(d0.y, -d0.x), n1 = new Vector2(d1.y, -d1.x);
            Vector2 m = n0 + n1; float ml = m.magnitude;
            if (ml < 1e-4f) { o[i] = b + (n0.sqrMagnitude > 0 ? n0 : n1) * d; continue; }
            m /= ml; float cos = Mathf.Max(Vector2.Dot(m, n0.sqrMagnitude > 0 ? n0 : n1), .4f);
            o[i] = b + m * (d / cos);
        }
        return o;
    }
    // Parapet wall with a coping above the roof line and a cornice band just below it.
    static void Parapet(Vector2[] p, float h, int style, Vector3 cen, float area)
    {
        var wall = Chunk(cen, "wall" + style); var cor = Chunk(cen, "cornice");
        var outr = Offset(p, .22f); var inr = Offset(p, -.25f);
        float ph = area > 400 ? 1.1f : .8f, c0 = h - .55f, c1 = h - .2f;
        int n = p.Length;
        Vector3 A(Vector2 v, float y) => new Vector3(v.x, y, v.y);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; if ((p[j] - p[i]).sqrMagnitude < .0025f) continue;
            float L = Vector2.Distance(p[i], p[j]); Vector2 u0 = Vector2.zero, u1 = new Vector2(0, ph), u2 = new Vector2(L, ph), u3 = new Vector2(L, 0);   // UVs in metres
            wall.Quad(A(p[i], h), A(p[i], h + ph), A(p[j], h + ph), A(p[j], h), u0, u1, u2, u3);
            wall.Quad(A(inr[j], h), A(inr[j], h + ph), A(inr[i], h + ph), A(inr[i], h), u0, u1, u2, u3);
            cor.Quad(A(p[i], h + ph), A(inr[i], h + ph), A(inr[j], h + ph), A(p[j], h + ph));
            if (GlassStyle(style)) continue;            // glass towers: no masonry cornice
            cor.Quad(A(outr[i], c0), A(outr[i], c1), A(outr[j], c1), A(outr[j], c0));
            cor.Quad(A(p[i], c0), A(outr[i], c0), A(outr[j], c0), A(p[j], c0));
            cor.Quad(A(outr[i], c1), A(p[i], c1), A(p[j], c1), A(outr[j], c1));
        }
    }
    // Rooftop plant: AC units, vents, ducts and a stair / lift housing on big roofs.
    static void RoofStuff(Vector2[] p, float h, Vector3 cen, float area, int seed)
    {
        if (area < 120) return;
        var mb = Chunk(cen, "roofbox"); var r = new System.Random(seed);
        float minx = float.MaxValue, maxx = float.MinValue, minz = float.MaxValue, maxz = float.MinValue;
        foreach (var v in p) { minx = Mathf.Min(minx, v.x); maxx = Mathf.Max(maxx, v.x); minz = Mathf.Min(minz, v.y); maxz = Mathf.Max(maxz, v.y); }
        int count = Mathf.Clamp((int)(area / 200f), 1, 8);
        for (int k = 0, tries = 0; k < count && tries < 60; tries++)
        {
            var q = new Vector2(Mathf.Lerp(minx, maxx, (float)r.NextDouble()), Mathf.Lerp(minz, maxz, (float)r.NextDouble()));
            float sx = .9f + (float)r.NextDouble() * 2.2f, sz = .9f + (float)r.NextDouble() * 1.6f, sy = .7f + (float)r.NextDouble() * 1.1f;
            bool ok = true;
            foreach (var c in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
                if (!InPoly(q + new Vector2(c.x * (sx / 2 + 1.2f), c.y * (sz / 2 + 1.2f)), p)) { ok = false; break; }
            if (!ok) continue;
            int kind = r.Next(5);
            if (kind <= 1) { mb.BoxC(new Vector3(q.x, h + sy / 2, q.y), new Vector3(sx, sy, sz)); mb.Cyl(new Vector3(q.x, h + sy, q.y), Mathf.Min(sx, sz) * .32f, Mathf.Min(sx, sz) * .32f, .12f, 12); }
            else if (kind == 2) { for (int t = 0; t < 3; t++) mb.Cyl(new Vector3(q.x + t * .6f - .6f, h, q.y), .14f, .14f, 1.1f + t * .2f, 8); }
            else if (kind == 3) { mb.BoxC(new Vector3(q.x, h + .35f, q.y), new Vector3(sx * 1.6f, .45f, .5f)); mb.BoxC(new Vector3(q.x - sx * .8f, h + .7f, q.y), new Vector3(.6f, 1.4f, .6f)); }
            else { mb.Cyl(new Vector3(q.x, h, q.y), .9f, .9f, 2.2f, 14); mb.Cyl(new Vector3(q.x, h + 2.2f, q.y), .95f, .2f, .5f, 14); }
            k++;
        }
        if (area > 500)
        {
            var c2 = Centroid(p);
            if (InPoly(c2 + new Vector2(3, 3), p) && InPoly(c2 - new Vector2(3, 3), p)) mb.BoxC(new Vector3(c2.x, h + 1.6f, c2.y), new Vector3(4.5f, 3.2f, 3.6f));
        }
    }
    // Light band around the top floors: the crown lighting of the real towers (comes on at dusk, see Game).
    static void Crown(Vector2[] p, float h, int crown, Vector3 cen)
    {
        var mb = Chunk(cen, "crown" + crown); var o = Offset(p, .14f); int n = p.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; if ((o[j] - o[i]).sqrMagnitude < .01f) continue;
            mb.Quad(new Vector3(o[i].x, h - 6f, o[i].y), new Vector3(o[i].x, h + .4f, o[i].y), new Vector3(o[j].x, h + .4f, o[j].y), new Vector3(o[j].x, h - 6f, o[j].y));
        }
    }
    // Projecting stone band (cornice, ledge) around a footprint between y0 and y1.
    static void Band(Vector2[] p, float d, float y0, float y1, MB mb)
    {
        var o = Offset(p, d); int n = p.Length;
        Vector3 A(Vector2 v, float y) => new Vector3(v.x, y, v.y);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n; if ((p[j] - p[i]).sqrMagnitude < .0025f) continue;
            mb.Quad(A(o[i], y0), A(o[i], y1), A(o[j], y1), A(o[j], y0));
            mb.Quad(A(p[i], y0), A(o[i], y0), A(o[j], y0), A(p[j], y0));
            mb.Quad(A(o[i], y1), A(p[i], y1), A(p[j], y1), A(o[j], y1));
        }
    }
    static void Ring(Vector2[] outer, Vector2[] inner, float y, MB mb)
    {
        int n = outer.Length; Vector3 A(Vector2 v) => new Vector3(v.x, y, v.y);
        for (int i = 0; i < n; i++) { int j = (i + 1) % n; mb.Quad(A(outer[i]), A(inner[i]), A(inner[j]), A(outer[j])); }
    }
    // The Venetian's copy of St Mark's Campanile: brick shaft, white arcaded belfry, brick attic, green pyramid spire, gilded angel.
    static void Campanile(Vector2[] p, float h, Vector3 cen)
    {
        float y1 = h * .5f, y2 = h * .61f, y3 = h * .7f;
        var brick = Chunk(cen, "brick"); var white = Chunk(cen, "landmark"); var dark = Chunk(cen, "dark");
        Walls(p, 0, y1, brick, 0, 0);
        Band(p, .35f, y1 - .8f, y1, white);
        var bel = Offset(p, -.5f); Ring(p, bel, y1, white);
        Walls(bel, y1, y2, white, 0, 0);
        for (int i = 0; i < bel.Length; i++)                         // four arched openings a side
        {
            Vector2 a = bel[i], b = bel[(i + 1) % bel.Length]; float L = Vector2.Distance(a, b); if (L < 3) continue;
            Vector2 dd = (b - a) / L, o = new Vector2(dd.y, -dd.x) * .04f;
            for (int k = 0; k < 4; k++)
            {
                Vector2 q0 = a + dd * (L * (k + .18f) / 4) + o, q1 = a + dd * (L * (k + .82f) / 4) + o;
                dark.Quad(new Vector3(q0.x, y1 + 1.2f, q0.y), new Vector3(q0.x, y2 - 2.4f, q0.y), new Vector3(q1.x, y2 - 2.4f, q1.y), new Vector3(q1.x, y1 + 1.2f, q1.y));
            }
        }
        var att = Offset(p, -.2f);
        Band(bel, .6f, y2, y2 + .8f, white);
        Walls(att, y2 + .8f, y3, brick, 0, 0);
        Band(att, .25f, y3 - .5f, y3, white);
        Pyramid(att, y3, h - 3.2f, Chunk(cen, "copper"));
        Chunk(cen, "gold").BoxC(new Vector3(cen.x, h - 1.7f, cen.z), new Vector3(.7f, 3f, .7f));
    }
    // Sphere: the 157 m LED globe east of the Venetian, 112 m tall with its bottom sunk into the base.
    static void BuildSphere(Vector2[] poly, float h, Vector3 cen)
    {
        float R = Mathf.Min(78.5f, Mathf.Sqrt(Mathf.Abs(Area(poly)) / Mathf.PI)), yc = h - R;
        SphereLED.Build(cen + Vector3.up * yc, R, root, new Vector3(-1f, 0f, -.25f));
        float rg = Mathf.Sqrt(Mathf.Max(1f, R * R - yc * yc));
        Chunk(cen, "dark").Cyl(cen, rg + 1.2f, rg + .4f, 1.6f, 72);
        sphereCentre = cen + Vector3.up * yc; sphereR = R;
    }
    public static Vector3 sphereCentre; public static float sphereR;
    static void Eiffel(Vector2[] poly, float h)
    {
        var c = Centroid(poly); var C = new Vector3(c.x, 0, c.y); float hs = Mathf.Clamp(Mathf.Sqrt(Mathf.Abs(Area(poly))) * .5f, 10, 28);
        var mb = Chunk(C, "bronze");
        foreach (var (sx, sz) in new[] { (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
        {
            Vector3 foot = C + new Vector3(sx * hs, 0, sz * hs), knee = C + new Vector3(sx * hs * .32f, h * .36f, sz * hs * .32f);
            var d = knee - foot; mb.BoxR((foot + knee) / 2, new Vector3(3.2f, 3.2f, d.magnitude), Quaternion.LookRotation(d.normalized));
        }
        mb.BoxC(C + Vector3.up * h * .33f, new Vector3(hs * 1.25f, 2.2f, hs * 1.25f));
        int seg = 6; for (int k = 0; k < seg; k++)
        {
            float f0 = .36f + k * .1f, f1 = f0 + .1f, w = Mathf.Lerp(hs * .66f, 1.8f, (k + .5f) / seg);
            mb.BoxC(C + Vector3.up * h * (f0 + f1) / 2, new Vector3(w, h * .1f, w));
        }
        mb.BoxC(C + Vector3.up * h * .6f, new Vector3(hs * .55f, 1.6f, hs * .55f));
        Chunk(C, "dark").Cyl(C + Vector3.up * h * .96f, .5f, .2f, h * .08f, 6);
        Chunk(C, "beacon").BoxC(C + Vector3.up * h * 1.04f, Vector3.one * .9f);
    }
    static void StratPod(Vector3 c, float h)
    {
        Chunk(c, "landmark").Cyl(c + Vector3.up * h * .78f, 26, 26, 1.6f, 36);
        Chunk(c, "glass").Cyl(c + Vector3.up * (h * .78f + 1.6f), 23, 19, 18, 36);
        Chunk(c, "landmark").Cyl(c + Vector3.up * (h * .78f + 19.6f), 21, 12, 5, 36);
        Chunk(c, "dark").Cyl(c + Vector3.up * h, 1.2f, .4f, 40, 8);
        Chunk(c, "beacon").BoxC(c + Vector3.up * (h + 40), Vector3.one * 1.4f);
        Chunk(c, "neon0").Cyl(c + Vector3.up * (h * .78f + .6f), 26.3f, 26.3f, .5f, 48, false);
    }
    static void MapPolyShape(Vector2[] p, string key, Vector3 anchor, float y) => FlatPoly(p, y, Chunk(anchor, key));

    // ------------------------------------------------------------------ areas
    class Lot { public Vector2[] p; public List<int> tris; public Vector3 c; public float yaw; }
    static readonly List<Lot> lots = new List<Lot>();
    static void BuildAreas()
    {
        string[] keys = { "parking", "grass", "water", "pool", "sandpit", "dirt" }; float[] ys = { .012f, .02f, .06f, .07f, .022f, .01f };
        foreach (var a in data.areas)
        {
            int n = a.p.Length / 2; if (n < 3) continue;
            var poly = new Vector2[n]; for (int i = 0; i < n; i++) poly[i] = new Vector2(a.p[2 * i], a.p[2 * i + 1]);
            var c = Centroid(poly); var cen = new Vector3(c.x, 0, c.y); if (!InBounds(cen, 300)) continue;
            var tris = Triangulate(poly);
            FlatPoly(poly, ys[a.k], Chunk(cen, keys[a.k]), a.k == 0 ? 12 : 6, tris);
            if (a.k == 3) FlatPoly(Offset(Area(poly) < 0 ? Reversed(poly) : poly, 4.5f), .014f, Chunk(cen, "deck"), 6);
            if (a.k == 2 || a.k == 3) { FlatPoly(poly, .55f, Chunk(cen, "m_water"), 8, tris); WaterEdge(poly, a.k == 3, cen); }
            else if (a.k == 1) FlatPoly(poly, .2f, Chunk(cen, "m_park"), 8, tris);
            else if (a.k == 0)
            {
                FlatPoly(poly, .1f, Chunk(cen, "m_lot"), 8, tris);
                float best = 0, yaw = 0;
                for (int i = 0; i < n; i++) { var d = poly[(i + 1) % n] - poly[i]; if (d.sqrMagnitude > best) { best = d.sqrMagnitude; yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg; } }
                if (Mathf.Abs(Area(poly)) > 300) lots.Add(new Lot { p = poly, tris = tris, c = cen, yaw = yaw });
            }
        }
    }

    // ------------------------------------------------------------------ points of interest: stores, casinos, landmarks
    static bool Entrance(Vector3 poi, out Vector3 door, out Vector3 outward)
    {
        door = poi; outward = Vector3.forward; float best = 75; bool found = false; var q = new Vector2(poi.x, poi.z);
        foreach (int bi in new List<int>(GridNear(bldGrid, 80, poi, 80)))
        {
            var p = bpoly[bi]; if (p == null || bh[bi] < 3 || data.buildings[bi].k == 3) continue;
            bool inside = InPoly(q, p);
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], b = p[(i + 1) % p.Length]; var c = ClosestOnSeg(q, a, b); float d = Vector2.Distance(c, q) * (inside ? .25f : 1f);
                if (d < best) { best = d; found = true; var e = (b - a).normalized; door = new Vector3(c.x, 0, c.y); outward = new Vector3(e.y, 0, -e.x); }
            }
        }
        return found;
    }
    public static int NearestEdge(Vector3 p, float maxD, bool trafficOnly, int maxCls, out float t, out float dist)
    {
        int best = -1; t = 0; dist = maxD;
        foreach (int ei in GridNear(edgeGrid, 40, p, maxD))
        {
            var e = edges[ei]; if (trafficOnly && !e.traffic) continue; if (e.cls > maxCls) continue;
            float tt = Mathf.Clamp(Vector3.Dot(Flat(p - e.pa), e.dir), 0, e.len); float d = Vector3.Distance(Flat(e.pa + e.dir * tt), Flat(p));
            if (d < dist) { dist = d; best = ei; t = tt; }
        }
        return best;
    }
    static Vector3 CurbLane(int ei, float t, out float yaw)
    {
        var e = edges[ei]; t = Mathf.Clamp(t, 4, Mathf.Max(4, e.len - 4)); yaw = Mathf.Atan2(e.dir.x, e.dir.z) * Mathf.Rad2Deg;
        return e.At(t) + e.right * e.LaneOffset(e.lanes - 1);
    }

    static void BuildPois()
    {
        var used = new Dictionary<string, List<Vector3>>(); int ci = 0; var usedTowers = new HashSet<int>();
        bool Spaced(string k, Vector3 p, float d) { if (!used.TryGetValue(k, out var l)) used[k] = l = new List<Vector3>(); foreach (var q in l) if ((q - p).sqrMagnitude < d * d) return false; l.Add(p); return true; }
        foreach (var poi in data.pois)
        {
            var p = new Vector3(poi.x, 0, poi.z); if (!InBounds(p, 0)) continue;
            switch (poi.k)
            {
                case "casino":
                    {
                        if (!Spaced("casino", p, 150)) break;
                        int tower = -1; float th = 30;
                        foreach (int bi in new List<int>(GridNear(bldGrid, 80, p, 220))) if (bpoly[bi] != null && bh[bi] > th && !usedTowers.Contains(bi) && (bcen[bi] - p).sqrMagnitude < 220 * 220 && data.buildings[bi].k != 3) { th = bh[bi]; tower = bi; }
                        string name = CASINO_NAMES[ci++ % CASINO_NAMES.Length]; int col = Hash(ci * 31) % NEON.Length;
                        Vector3 anchor = tower >= 0 ? bcen[tower] : p;
                        int ei = NearestEdge(anchor, 320, false, 2, out float et, out _);
                        Vector3 pylon = p, face = Vector3.forward;
                        if (ei >= 0)
                        {
                            var e = edges[ei]; var rp = e.At(et); var toward = Flat(anchor - rp).normalized; float sgn = Mathf.Sign(Vector3.Dot(toward, e.right)); if (sgn == 0) sgn = 1;
                            pylon = Flat(rp) + e.right * sgn * (e.halfW + 4f); face = -e.right * sgn;
                            Pylon(pylon, name, e.dir);
                        }
                        stores.Add(new StoreSpot { kind = StoreKind.Casino, name = name, pos = pylon - face * 2.5f + Vector3.up * CURB, radius = 5 });
                        if (tower >= 0)
                        {
                            usedTowers.Add(tower); var tp = bpoly[tower]; float top = bh[tower];
                            var nm = Chunk(bcen[tower], "neon" + col);
                            for (int i = 0; i < tp.Length; i++)
                            {
                                Vector2 a = tp[i], b = tp[(i + 1) % tp.Length]; float L = Vector2.Distance(a, b); if (L < .5f) continue; var d = (b - a) / L; var o = new Vector2(d.y, -d.x) * .35f;
                                var c = (a + b) / 2 + o; nm.BoxR(new Vector3(c.x, top + .3f, c.y), new Vector3(.35f, .35f, L), Quaternion.LookRotation(new Vector3(d.x, 0, d.y)));
                                if (i % Mathf.Max(1, tp.Length / 3) == 0) nm.BoxC(new Vector3(a.x + o.x, top * .55f, a.y + o.y), new Vector3(.32f, top * .9f, .32f));
                            }
                            Chunk(bcen[tower], "beacon").BoxC(bcen[tower] + Vector3.up * (top + 1.2f), Vector3.one * 1.1f);
                            // sign on the tower face looking at the road
                            var q = new Vector2(pylon.x, pylon.z); float bd = float.MaxValue; Vector2 best = tp[0]; Vector2 bn = Vector2.up; float bl = 10;
                            for (int i = 0; i < tp.Length; i++) { Vector2 a = tp[i], b = tp[(i + 1) % tp.Length]; var c = ClosestOnSeg(q, a, b); float d = Vector2.Distance(c, q); if (d < bd && Vector2.Distance(a, b) > 8) { bd = d; best = (a + b) / 2; var e = (b - a).normalized; bn = new Vector2(e.y, -e.x); bl = Vector2.Distance(a, b); } }
                            Sign(name, NEON[col], new Vector3(best.x + bn.x * .3f, top - Mathf.Min(14, top * .1f), best.y + bn.y * .3f), new Vector3(bn.x, 0, bn.y), Mathf.Min(bl * .85f, 46));
                        }
                        break;
                    }
                case "mart":
                case "clothes":
                    {
                        if (poi.k == "clothes" && Spaced("guns", p, 900) && Entrance(p, out var gd, out var go))
                        {
                            stores.Add(new StoreSpot { kind = StoreKind.Guns, name = "Silver State Arms", pos = gd + go * 2.6f + Vector3.up * CURB });
                            Sign("SILVER STATE ARMS", NEON[3], gd + go * .2f + Vector3.up * 4.5f, go, 12, .15f, true); StoreFront(gd, go); break;
                        }
                        if (!Spaced(poi.k, p, poi.k == "mart" ? 260 : 340)) break;
                        if (!Entrance(p, out var door, out var outw)) break;
                        bool mart = poi.k == "mart"; string title = mart ? "24/7 MART" : "THREADS";
                        stores.Add(new StoreSpot { kind = mart ? StoreKind.Mart : StoreKind.Clothes, name = mart ? "24/7 Mart" : "Threads Clothing", pos = door + outw * 2.6f + Vector3.up * CURB });
                        Sign(title, mart ? NEON[4] : NEON[0], door + outw * .2f + Vector3.up * 4.3f, outw, 8, .17f, true);
                        StoreFront(door, outw);
                        break;
                    }
                case "dealer":
                    {
                        if (!Spaced("dealer", p, 500) || !Entrance(p, out var door, out var outw)) break;
                        int ei = NearestEdge(door, 160, true, 4, out float et, out _); if (ei < 0) break;
                        var sp = CurbLane(ei, et, out float yaw);
                        stores.Add(new StoreSpot { kind = StoreKind.Dealer, name = "Desert Motors", pos = door + outw * 2.6f + Vector3.up * CURB, radius = 4, spawn = sp, spawnYaw = yaw });
                        Sign("DESERT MOTORS", NEON[1], door + outw * .2f + Vector3.up * 5f, outw, 12, .17f, true);
                        var along = new Vector3(outw.z, 0, -outw.x); CarType[] types = { CarType.Sport, CarType.Suv, CarType.Sedan, CarType.Sport };
                        for (int k = 0; k < 4; k++) displayCars.Add(new DisplayCar { type = types[k], pos = door + outw * 9f + along * (k * 6.5f - 9.75f), yaw = Mathf.Atan2(-outw.x, -outw.z) * Mathf.Rad2Deg + 25 });
                        break;
                    }
                case "paint":
                    {
                        if (!Spaced("paint", p, 650)) break;
                        int ei = NearestEdge(p, 120, true, 4, out float et, out _); if (ei < 0) break;
                        var zone = CurbLane(ei, et, out _);
                        stores.Add(new StoreSpot { kind = StoreKind.Paint, name = "Paint & Go", pos = zone, radius = 5.5f });
                        if (Entrance(p, out var door, out var outw)) Sign("PAINT & GO", NEON[3], door + outw * .2f + Vector3.up * 4.5f, outw, 9, .17f, true);
                        break;
                    }
                case "fuel":
                    {
                        if (!Spaced("fuel", p, 120)) break;
                        GasStation(p, Hash((int)(p.x * 7 + p.z * 13)) % FUEL.Length);
                        if (Spaced("mart", p, 260) && Entrance(p, out var door, out var outw))
                        {
                            stores.Add(new StoreSpot { kind = StoreKind.Mart, name = "24/7 Mart", pos = door + outw * 2.6f + Vector3.up * CURB });
                            Sign("24/7 MART", NEON[4], door + outw * .2f + Vector3.up * 4.0f, outw, 7, .17f, true);
                        }
                        break;
                    }
                case "wheel": Ferris(p); break;
                case "landmark":
                    if (poi.n == "Fountains of Bellagio") Fountains(p);
                    break;
            }
        }
        // the famous sign at the south end of the Strip
        Vector2 south = new Vector2(0, float.MaxValue); foreach (var v in stripLine) if (InBounds(new Vector3(v.x, 0, v.y), 0) && v.y < south.y) south = v;
        if (south.y < float.MaxValue) WelcomeSign(new Vector3(south.x + 14, 0, south.y + 40));
    }

    // Gas station: canopy (the mapped one, or a new one by the road), branded fascia, light panels, pump islands with
    // pumps and bollards, support columns and a price sign by the road.
    static void GasStation(Vector3 p, int brand)
    {
        var B = FUEL[brand];
        int best = -1; float bd = 50 * 50;
        foreach (int bi in new List<int>(GridNear(bldGrid, 80, p, 60)))
        {
            if (bpoly[bi] == null || data.buildings[bi].k != 3) continue;
            float a = Mathf.Abs(Area(bpoly[bi])), d = (bcen[bi] - p).sqrMagnitude;
            if (a > 70 && a < 2600 && d < bd) { bd = d; best = bi; }
        }
        Vector2[] poly; float h;
        int ei = NearestEdge(p, 120, true, 5, out float et, out _);
        if (best >= 0) { poly = bpoly[best]; h = Mathf.Max(4.5f, bh[best]); }
        else
        {
            if (ei < 0) return;
            var e = edges[ei]; var rp = Flat(e.At(et)); var toward = Flat(p - rp); float sg = Mathf.Sign(Vector3.Dot(toward, e.right)); if (sg == 0) sg = 1;
            var c = rp + e.right * sg * (e.halfW + 14f); Vector3 u = e.dir * 12f, v = e.right * 7f;
            poly = new[] { new Vector2(c.x - u.x - v.x, c.z - u.z - v.z), new Vector2(c.x + u.x - v.x, c.z + u.z - v.z), new Vector2(c.x + u.x + v.x, c.z + u.z + v.z), new Vector2(c.x - u.x + v.x, c.z - u.z + v.z) };
            if (Area(poly) < 0) System.Array.Reverse(poly);
            h = 5.4f;
            var cm = Chunk(c, "canopy"); FlatPoly(poly, h, cm); var tris = Triangulate(poly);
            for (int i = 0; i + 2 < tris.Count; i += 3) cm.Tri(new Vector3(poly[tris[i]].x, h - .8f, poly[tris[i]].y), new Vector3(poly[tris[i + 1]].x, h - .8f, poly[tris[i + 1]].y), new Vector3(poly[tris[i + 2]].x, h - .8f, poly[tris[i + 2]].y));
        }
        var c2 = Centroid(poly); var C = new Vector3(c2.x, 0, c2.y);
        // canopy axes from the longest edge
        Vector2 ax = Vector2.right; float longest = 0;
        for (int i = 0; i < poly.Length; i++) { var d = poly[(i + 1) % poly.Length] - poly[i]; if (d.magnitude > longest) { longest = d.magnitude; ax = d.normalized; } }
        var perp = new Vector2(-ax.y, ax.x);
        float lo = float.MaxValue, hi = float.MinValue, plo = float.MaxValue, phi = float.MinValue;
        foreach (var v in poly) { float s = Vector2.Dot(v - c2, ax), t = Vector2.Dot(v - c2, perp); lo = Mathf.Min(lo, s); hi = Mathf.Max(hi, s); plo = Mathf.Min(plo, t); phi = Mathf.Max(phi, t); }
        float len = hi - lo, wid = phi - plo;
        Vector3 A3 = new Vector3(ax.x, 0, ax.y), P3 = new Vector3(perp.x, 0, perp.y); var rot = Quaternion.LookRotation(P3);
        Vector3 mid = C + A3 * ((lo + hi) / 2) + P3 * ((plo + phi) / 2);
        // fascia band and light panels
        var band = Chunk(C, "fuelband" + brand); var outr = Offset(poly, .06f);
        for (int i = 0; i < outr.Length; i++)
        {
            int j = (i + 1) % outr.Length; if ((outr[j] - outr[i]).sqrMagnitude < .01f) continue;
            band.Quad(new Vector3(outr[i].x, h - 1.0f, outr[i].y), new Vector3(outr[i].x, h + .12f, outr[i].y), new Vector3(outr[j].x, h + .12f, outr[j].y), new Vector3(outr[j].x, h - 1.0f, outr[j].y));
        }
        var lights = Chunk(C, "fuellight");
        for (float s = -len / 2 + 2.5f; s <= len / 2 - 2.5f; s += 4f)
            for (float t = -wid / 2 + 2.5f; t <= wid / 2 - 2.5f; t += 4f)
            {
                var q = mid + A3 * s + P3 * t;
                if (InPoly(new Vector2(q.x, q.z), poly)) lights.BoxR(q + Vector3.up * (h - .86f), new Vector3(.9f, .04f, .9f), rot);
            }
        lampLights.Add(mid + Vector3.up * (h - 1.2f)); fuelStations.Add(mid); fuelDirs.Add(A3);
        // concrete forecourt
        { Vector3 fa = A3 * (len / 2 + 5), fb = P3 * (wid / 2 + 5); var fp = new[] { new Vector2(mid.x - fa.x - fb.x, mid.z - fa.z - fb.z), new Vector2(mid.x + fa.x - fb.x, mid.z + fa.z - fb.z), new Vector2(mid.x + fa.x + fb.x, mid.z + fa.z + fb.z), new Vector2(mid.x - fa.x + fb.x, mid.z - fa.z + fb.z) }; if (Area(fp) < 0) System.Array.Reverse(fp); FlatPoly(fp, .017f, Chunk(mid, "pave")); }
        // pump islands across the canopy, spaced along its length
        int n = Mathf.Clamp(Mathf.RoundToInt(len / 7.5f), 1, 6); float isl = Mathf.Clamp(wid - 4f, 3.5f, 7f);
        var conc = Chunk(C, "concrete"); var pump = Chunk(C, "pump"); var yel = Chunk(C, "yellow"); var dark = Chunk(C, "dark"); var head = Chunk(C, "fuelband" + brand);
        for (int k = 0; k < n; k++)
        {
            float s = (k + .5f) / n * len - len / 2; var q = mid + A3 * s;
            if (!InPoly(new Vector2(q.x, q.z), poly)) continue;
            conc.BoxR(q + Vector3.up * .09f, new Vector3(1.3f, .18f, isl), rot);
            for (int side = -1; side <= 1; side += 2)
            {
                var pp = q + P3 * side * (isl * .22f);
                pump.BoxR(pp + Vector3.up * (.18f + .82f), new Vector3(.55f, 1.64f, .9f), rot);
                head.BoxR(pp + Vector3.up * (.18f + 1.72f), new Vector3(.6f, .22f, .95f), rot);
                dark.BoxR(pp + Vector3.up * 1.3f + A3 * .28f, new Vector3(.02f, .38f, .5f), rot);
                dark.BoxR(pp + Vector3.up * 1.3f - A3 * .28f, new Vector3(.02f, .38f, .5f), rot);
                dark.BoxR(pp + Vector3.up * .75f + A3 * .3f, new Vector3(.08f, .12f, .12f), rot);
            }
            foreach (int end in new[] { -1, 1 })
            {
                var bp = q + P3 * end * (isl / 2 + .2f);
                yel.Cyl(bp, .1f, .1f, 1.05f, 10);
                conc.BoxR(q + P3 * end * (isl / 2 - .4f) + Vector3.up * (h / 2), new Vector3(.42f, h, .42f), rot);
            }
        }
        // price sign by the road
        if (ei >= 0)
        {
            var e = edges[ei]; var rp = Flat(e.At(et)); var toward = Flat(C - rp); float sg = Mathf.Sign(Vector3.Dot(toward, e.right)); if (sg == 0) sg = 1;
            var sp = rp + e.right * sg * (e.halfW + 3.2f) + e.dir * 6f;
            var fm = Chunk(sp, "frame"); var sr = Quaternion.LookRotation(e.dir);
            fm.BoxR(sp + Vector3.up * 2.15f, new Vector3(.35f, 4.3f, .35f), sr);      // pole up to the bottom of the price panel
            // panels span across the road (local x) so their wide faces (local +-z = road direction) look at the traffic
            Chunk(sp, "fuelband" + brand).BoxR(sp + Vector3.up * 7.2f, new Vector3(3.2f, 1.5f, .3f), sr);
            dark.BoxR(sp + Vector3.up * 5.35f, new Vector3(3.0f, 2.1f, .28f), sr);
            foreach (var f in new[] { e.dir, -e.dir })
            {
                SmallSign(B.name, B.text, sp + Vector3.up * 7.2f + f * .17f, f, 3.0f, 1.2f, 46);
                SmallSign("UNLEADED 4.39\nPREMIUM 4.89\nDIESEL 4.79", new Color(1f, .78f, .2f), sp + Vector3.up * 5.35f + f * .16f, f, 2.8f, 1.9f, 36);
            }
        }
    }

    // Shop entrance: aluminium frame, two display windows and a glass double door with pulls, lit from inside, under a canopy.
    static void StoreFront(Vector3 at, Vector3 outw)
    {
        var d = new Vector3(at.x, 0, at.z); var q = Quaternion.LookRotation(outw); var al = new Vector3(outw.z, 0, -outw.x); MB fr = Chunk(d, "frame"), gl = Chunk(d, "glass"), bk = Chunk(d, "storeglow"), st = Chunk(d, "concrete"); Vector3 P(float x, float y, float z) => d + al * x + Vector3.up * y + outw * z;
        st.BoxR(P(0, .04f, .75f), new Vector3(6.6f, .08f, 1.5f), q); bk.BoxR(P(0, 1.62f, .06f), new Vector3(6.1f, 2.95f, .03f), q); gl.BoxR(P(0, 1.62f, .17f), new Vector3(6.1f, 2.95f, .02f), q);
        foreach (float x in new[] { -3.1f, -1.0f, 0f, 1.0f, 3.1f }) fr.BoxR(P(x, 1.6f, .17f), new Vector3(x == 0 ? .07f : .1f, 3.1f, .12f), q);
        foreach (float y in new[] { .1f, .42f, 2.35f, 3.12f }) fr.BoxR(P(0, y, .17f), new Vector3(6.3f, y == 2.35f ? .08f : .12f, .12f), q);
        foreach (float x in new[] { -.16f, .16f }) fr.BoxR(P(x, 1.2f, .27f), new Vector3(.035f, .75f, .035f), q);
        fr.BoxR(P(0, 3.42f, .75f), new Vector3(6.9f, .16f, 1.5f), q);
    }

    static void Pylon(Vector3 p, string name, Vector3 roadDir)
    {
        var fm = Chunk(p, "frame"); var q = Quaternion.LookRotation(roadDir);
        fm.BoxC(p + Vector3.up * 11, new Vector3(1.8f, 22, 1.8f));
        fm.BoxR(p + Vector3.up * 26, new Vector3(8.8f, 13.4f, 1.1f), q);
        fm.BoxR(p + Vector3.up * 33.2f, new Vector3(9.4f, 1.1f, 1.6f), q);
        // screens face up and down the road
        foreach (var s in new[] { -1f, 1f })
            leds.Add(LedScreen.Create(root, p + Vector3.up * 26 + roadDir * s * .57f, Quaternion.LookRotation(-roadDir * s), 8.4f, 12.8f, name));
        var go = new GameObject("pylon col"); go.transform.SetParent(colRoot, false); go.transform.position = p + Vector3.up * 17; go.AddComponent<BoxCollider>().size = new Vector3(1.8f, 34, 1.8f);
    }

    static void Fountains(Vector3 c)
    {
        var root2 = new GameObject("Fountains").transform; root2.SetParent(root, false);
        var unit = new MB(); unit.Cyl(Vector3.zero, .45f, .15f, 1, 8, false); var mesh = unit.ToMesh("jet");
        for (int i = 0; i < 34; i++)
        {
            float a = Mathf.Lerp(-1.1f, 1.1f, i / 33f); var pos = c + new Vector3(Mathf.Sin(a) * 70, .05f, Mathf.Cos(a) * 30 - 10);
            var go = new GameObject("jet"); go.transform.SetParent(root2, false); go.transform.position = pos; go.transform.localScale = new Vector3(1, .01f, 1);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = jetMat; r.shadowCastingMode = ShadowCastingMode.Off;
            jets.Add(go.transform);
        }
    }

    static void Ferris(Vector3 c)
    {
        const float R = 74, hub = 82;
        var legs = Chunk(c, "landmark");
        foreach (var s in new[] { -1f, 1f }) foreach (var f in new[] { -1f, 1f })
                legs.BoxR(c + new Vector3(s * 6, hub / 2, f * 15), new Vector3(2.2f, hub + 6, 2.2f), Quaternion.Euler(f * 11, 0, 0));
        var w = new GameObject("High Roller").transform; w.SetParent(root, false); w.position = c + Vector3.up * hub; ferris = w;
        var rim = new MB(); var cab = new MB(); var neon = new MB();
        foreach (var xo in new[] { -3f, 3f })
        {
            rim.Ring(new Vector3(xo, 0, 0), Vector3.up, Vector3.forward, R, 1.6f, 96);
            neon.Ring(new Vector3(xo * 1.03f, 0, 0), Vector3.up, Vector3.forward, R + 1.2f, .45f, 128);
            for (int i = 0; i < 28; i++) { float a = i * Mathf.PI * 2 / 28; var dir = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)); rim.BoxR(new Vector3(xo, 0, 0) + dir * R / 2, new Vector3(.4f, .4f, R), Quaternion.LookRotation(dir)); }
        }
        rim.BoxC(Vector3.zero, new Vector3(9, 5, 5));
        for (int i = 0; i < 28; i++) { float a = i * Mathf.PI * 2 / 28; var p = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a)) * (R + 3.5f); cab.BoxR(p, new Vector3(7, 6, 9), Quaternion.identity); }
        rim.Build("Rim", Mats.Lit(new Color(.92f, .92f, .9f), .5f, .2f), w);
        cab.Build("Cabins", Mats.Glass(new Color(.5f, .7f, .8f, .45f)), w);
        wheelNeonMat = Mats.Unlit(NEON[0] * 2); neon.Build("Neon", wheelNeonMat, w, false);
        var go = new GameObject("wheel col"); go.transform.SetParent(colRoot, false); go.transform.position = c + Vector3.up * 30; go.AddComponent<BoxCollider>().size = new Vector3(16, 60, 34);
    }

    static void WelcomeSign(Vector3 p)
    {
        var fm = Chunk(p, "frame"); fm.BoxC(p + new Vector3(-1.5f, 2.6f, 0), new Vector3(.3f, 5.2f, .3f)); fm.BoxC(p + new Vector3(1.5f, 2.6f, 0), new Vector3(.3f, 5.2f, .3f));
        var go = new GameObject("Welcome Sign"); go.transform.SetParent(root, false); go.transform.position = p + new Vector3(0, 7.6f, 0); go.transform.rotation = Quaternion.LookRotation(Vector3.forward);
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(820, 660); go.transform.localScale = Vector3.one * .01f;
        var mat = new Material(Shader.Find("UI/Default")); signMats.Add(mat);
        var dia = UIImage(go.transform, "diamond", mat, new Vector2(.5f, .5f), new Vector2(.5f, .5f)); dia.color = new Color(.97f, .96f, .9f);
        dia.rectTransform.sizeDelta = new Vector2(470, 470); dia.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); dia.rectTransform.localScale = new Vector3(1.22f, .98f, 1);
        void Line(string s, float y0, float y1, Color c) { var t = UIText(go.transform, s, display, 90, mat, TextAnchor.MiddleCenter); t.color = c; t.rectTransform.anchorMin = new Vector2(.12f, y0); t.rectTransform.anchorMax = new Vector2(.88f, y1); }
        Line("WELCOME TO", .66f, .76f, Hex("c4202f")); Line("FABULOUS", .56f, .66f, Hex("1c3d8f")); Line("LAS VEGAS", .38f, .56f, Hex("c4202f")); Line("NEVADA", .28f, .38f, Hex("1c3d8f"));
        var col = new GameObject("welcome col"); col.transform.SetParent(colRoot, false); col.transform.position = p + new Vector3(0, 5, 0); col.AddComponent<BoxCollider>().size = new Vector3(4, 10, .8f);
    }

    // ------------------------------------------------------------------ desert and mountains
    public static float Dune(float x, float z)
    {
        float ex = Mathf.Max(0, Mathf.Abs(x) - BX - 650), ez = Mathf.Max(0, Mathf.Abs(z) - BZ - 650), e = Mathf.Max(ex, ez);
        if (e <= 0) return 0;
        float s = Mathf.SmoothStep(0, 1, e / 300f), far = Mathf.SmoothStep(0, 1, (e - 800) / 3000f);
        return s * (Mathf.Sin(x * .021f) * Mathf.Cos(z * .017f) * 2.2f + Mathf.Sin(x * .05f + z * .03f) * .7f + 1.6f) + far * (Mathf.Sin(x * .004f) * Mathf.Cos(z * .005f) * 40 + 30);
    }
    public static float GroundH(float x, float z) => Dune(x, z);
    static Collider desert;
    // loose sand outside the city; everything in town is paved or hard-packed
    public static bool Sand(Collider c, Vector3 p) => c == desert && !InBounds(p, 120);
    static void BuildDesert()
    {
        const float E = 13000; const int S = 150;
        var v = new Vector3[(S + 1) * (S + 1)]; var uv = new Vector2[v.Length]; var t = new int[S * S * 6];
        for (int j = 0; j <= S; j++) for (int i = 0; i <= S; i++)
            {
                float x = -E + 2 * E * i / S, z = -E + 2 * E * j / S; v[j * (S + 1) + i] = new Vector3(x, Dune(x, z) - .02f, z); uv[j * (S + 1) + i] = new Vector2(x / 6f, z / 6f);
            }
        int k = 0;
        for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) { int a = j * (S + 1) + i, b = a + S + 1; t[k++] = a; t[k++] = b; t[k++] = b + 1; t[k++] = a; t[k++] = b + 1; t[k++] = a + 1; }
        var m = new Mesh { name = "Desert", indexFormat = IndexFormat.UInt32 }; m.vertices = v; m.uv = uv; m.triangles = t; m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        var go = new GameObject("Desert"); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>().sharedMesh = m;
        go.AddComponent<MeshRenderer>().sharedMaterial = Mats.Ground("sandy_gravel", 6f, 2.1f, "macro_sand", 70f, new Color(.92f, .88f, .82f));
        var dc = go.AddComponent<MeshCollider>(); dc.sharedMesh = m; desert = dc;
        var mb = new MB();
        for (int i = 0; i < 80; i++)
        {
            float a = i / 80f * Mathf.PI * 2 + RR(-.03f, .03f), rad = RR(15000, 22000), Rr = RR(2600, 5200), H = RR(700, 1900) * (Mathf.Cos(a) < -.3f ? 1.5f : 1f);
            var c = new Vector3(Mathf.Cos(a) * rad, -40, Mathf.Sin(a) * rad); const int seg = 14, rings = 6; var grid = new Vector3[rings + 1, seg];
            for (int rr = 0; rr <= rings; rr++) for (int s = 0; s < seg; s++)
                {
                    float f = rr / (float)rings, ang = s * Mathf.PI * 2 / seg, noise = 1 + .28f * Mathf.Sin(ang * 3 + i) * Mathf.Cos(f * 5 + i * 2) + .1f * Mathf.Sin(ang * 7);
                    grid[rr, s] = c + new Vector3(Mathf.Cos(ang) * Rr * (1 - f) * noise, H * Mathf.Pow(f, .85f) * (1 + .12f * Mathf.Sin(ang * 5 + i)), Mathf.Sin(ang) * Rr * (1 - f) * noise);
                }
            for (int rr = 0; rr < rings; rr++) for (int s = 0; s < seg; s++) { int s1 = (s + 1) % seg; mb.Quad(grid[rr, s], grid[rr + 1, s], grid[rr + 1, s1], grid[rr, s1]); }
        }
        mb.Build("Mountains", Mats.Lit(new Color(.47f, .37f, .31f), .05f), root, false, true);
        // cacti out in the desert
        var cm = new List<Matrix4x4>();
        for (int i = 0; i < 380; i++)
        {
            float x = RR(-BX - 1500, BX + 1500), z = RR(-BZ - 1500, BZ + 1500); if (InBounds(new Vector3(x, 0, z), 700)) continue;
            float sc = RR(.7f, 1.4f); cm.Add(Matrix4x4.TRS(new Vector3(x, Dune(x, z) - .1f, z), Quaternion.Euler(0, RR(0, 360), 0), new Vector3(sc, sc * RR(.8f, 1.3f), sc)));
        }
        Combine(Game.I.cactus, cm, "Cacti", true, 80);
    }

    // ------------------------------------------------------------------ Blender props, combined into few meshes
    static Material PropMat(string n)
    {
        n = n.Replace(" (Instance)", "");
        switch (n)
        {
            case "Bark": return Mats.Lit(new Color(.42f, .34f, .25f), .08f);
            case "Leaf": return Mats.Double(new Color(.2f, .36f, .12f), .25f);
            case "Nut": return Mats.Lit(new Color(.3f, .2f, .09f), .3f);
            case "Metal": return Mats.Lit(new Color(.17f, .18f, .19f), .55f, .8f);
            case "Bulb": return bulbMat;
            case "Cactus": return Mats.Lit(new Color(.23f, .37f, .18f), .25f);
            default: return Mats.Lit(new Color(.6f, .58f, .55f), .15f);
        }
    }
    static void Combine(GameObject prefab, List<Matrix4x4> places, string name, bool shadows, int chunk = 60)
    {
        if (!prefab || places.Count == 0) return;
        var cache = new Dictionary<string, Material>();
        foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>(); if (!mesh || !mr) continue;
            Matrix4x4 local = mf.transform.localToWorldMatrix;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                string mn = s < mr.sharedMaterials.Length && mr.sharedMaterials[s] ? mr.sharedMaterials[s].name : "Default";
                if (!cache.TryGetValue(mn, out var mat)) cache[mn] = mat = PropMat(mn);
                for (int c0 = 0; c0 < places.Count; c0 += chunk)
                {
                    int cnt = Mathf.Min(chunk, places.Count - c0); var ci = new CombineInstance[cnt];
                    for (int k = 0; k < cnt; k++) ci[k] = new CombineInstance { mesh = mesh, subMeshIndex = s, transform = places[c0 + k] * local };
                    var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; m.CombineMeshes(ci, true, true); m.RecalculateBounds();
                    var go = new GameObject($"{name} {mn} {c0}"); go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
                    r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }
            }
        }
    }
    static void PlaceProps()
    {
        var G = Game.I; var palms = new List<Matrix4x4>(); var lamps = new List<Matrix4x4>();
        Vector3 lpLocal = new Vector3(2.55f, 9.3f, 0);
        if (G.lamp) { var lp = G.lamp.transform.Find("LightPoint"); if (lp) lpLocal = G.lamp.transform.InverseTransformPoint(lp.position); }
        // sort by position so each combined chunk is spatially compact (better culling)
        furniture.Sort((a, b) => { var pa = a.m.GetColumn(3); var pb = b.m.GetColumn(3); int ka = Mathf.FloorToInt(pa.x / 300) * 1000 + Mathf.FloorToInt(pa.z / 300), kb = Mathf.FloorToInt(pb.x / 300) * 1000 + Mathf.FloorToInt(pb.z / 300); return ka.CompareTo(kb); });
        bool newLamp = Props.Has("street_lamp"), newPalm = Props.Has("palm_fan"); int pi = 0;
        for (int pass = 0; pass < 2; pass++) foreach (var (m, lamp) in furniture)
        {
            if (lamp != (pass == 0)) continue; Vector3 p = m.GetColumn(3); p.y = CURB; if (!lamp && newPalm && Props.Taken(p, 3.2f)) continue;
            if (lamp && newLamp) { lampLights.Add(m.MultiplyPoint3x4(new Vector3(.9f, 7.7f, 0))); Props.Add("street_lamp", p, m.rotation.eulerAngles.y, 1, lampLights.Count - 1); continue; }
            if (!lamp && newPalm) { float sc = m.lossyScale.x; Props.Add(pi++ % 5 == 4 ? "palm_date" : "palm_fan", p, m.rotation.eulerAngles.y, Mathf.Clamp(sc * .92f, .75f, 1.15f)); continue; }
            var go = new GameObject(lamp ? "lamp col" : "palm col"); go.transform.SetParent(colRoot, false); go.transform.position = p + Vector3.up * (lamp ? 4.5f : 3);
            var cc = go.AddComponent<CapsuleCollider>(); cc.radius = lamp ? .2f : .3f; cc.height = lamp ? 9 : 6;
            if (lamp) { lamps.Add(m); lampLights.Add(m.MultiplyPoint3x4(lpLocal)); } else palms.Add(m);
        }
        Combine(G.palm, palms, "Palms", true); Combine(G.lamp, lamps, "Lamps", true); StreetProps();
        // a few palms in gardens and around pools
        furniture.Clear();
    }

    // ------------------------------------------------------------------ spawn points
    static Vector3 Proj(double lat, double lon) => new Vector3((float)((lon - data.lon0) * System.Math.Cos(data.lat0 * System.Math.PI / 180) * 111320.0), 0, (float)((lat - data.lat0) * 110540.0));
    public static bool SnapToWalk(Vector3 p, float maxD, out int path, out float s)
    {
        path = -1; s = 0; float best = maxD;
        for (float r = 60; r <= maxD + 60; r += 120)
        {
            foreach (int wi in GridNear(walkGrid, 50, p, r))
            {
                var w = walks[wi];
                for (int i = 0; i < w.pts.Length - 1; i++)
                {
                    var a = w.pts[i]; var b = w.pts[i + 1]; var ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(Flat(p - a), Flat(ab)) / Mathf.Max(Flat(ab).sqrMagnitude, 1e-4f));
                    float d = Vector3.Distance(Flat(a + ab * t), Flat(p)); if (d < best) { best = d; path = wi; s = w.cum[i] + t * (w.cum[i + 1] - w.cum[i]); }
                }
            }
            if (path >= 0) return true;
        }
        return false;
    }
    static void Spawns()
    {
        Vector3 bell = Vector3.zero; foreach (var p in data.pois) if (p.k == "casino" && p.n == "Bellagio") bell = new Vector3(p.x, 0, p.z);
        // a Strip sidewalk spot in front of the Bellagio (the same one since the first version: missions and tests count on it)
        int path = -1; float s = 0, best = 600; var old = new Vector3(-519, 0, -2041);
        foreach (int wi in new List<int>(GridNear(walkGrid, 50, bell, 600)))
        {
            var w = walks[wi]; if (!w.strip) continue;
            for (int i = 0; i + 1 < w.pts.Length; i++) { var a = w.pts[i]; var ab = w.pts[i + 1] - a; float t = Mathf.Clamp01(Vector3.Dot(old - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f)), d = Vector3.Distance(a + ab * t, old); if (d < best) { best = d; path = wi; s = Mathf.Lerp(w.cum[i], w.cum[i + 1], t); } }
        }
        if (path < 0 && walks.Count > 0) { path = 0; s = 0; }
        var tan = Vector3.forward; spawn = path >= 0 ? walks[path].Eval(s, out tan) : Vector3.zero; spawn.y = CURB; spawnYaw = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg;
        int ei = -1; float et = 0, bd = 200;
        foreach (int e in new List<int>(GridNear(edgeGrid, 40, spawn, 200)))
        {
            var E = edges[e]; if (!E.traffic || E.name == null || !E.name.Contains("Las Vegas Boulevard")) continue;
            float tt = Mathf.Clamp(Vector3.Dot(Flat(spawn - E.pa), E.dir), 0, E.len); float d = Vector3.Distance(Flat(E.pa + E.dir * tt), Flat(spawn));
            if (d < bd) { bd = d; ei = e; et = tt; }
        }
        if (ei < 0) ei = NearestEdge(spawn, 400, true, 4, out et, out _);
        heroPos = ei >= 0 ? CurbLane(ei, et + 6, out heroYaw) : spawn + Vector3.right * 6;
        titlePos = spawn + new Vector3(-30, 30, -170); titleLook = spawn + new Vector3(0, 70, 380);
        policeHQ = WalkPoint(Proj(36.1667, -115.1593)); hospital = WalkPoint(Proj(36.1336, -115.1360));
    }
    static Vector3 WalkPoint(Vector3 p) { if (SnapToWalk(p, 500, out int w, out float s)) { var q = walks[w].Eval(s, out _); q.y = CURB; return q; } return spawn; }

    // ------------------------------------------------------------------ queries used by gameplay
    public static bool RandomWalkNear(Vector3 p, float rmin, float rmax, out int path, out float s)
    {
        path = -1; s = 0;
        for (int tries = 0; tries < 24; tries++)
        {
            float a = Random.value * Mathf.PI * 2, r = Random.Range(rmin, rmax); var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
            var cand = GridNear(walkGrid, 50, q, 50); if (cand.Count == 0) continue;
            int wi = cand[Random.Range(0, cand.Count)]; var w = walks[wi];
            float ss = Random.value * w.len; var pt = w.Eval(ss, out _); float d = Vector3.Distance(Flat(pt), Flat(p));
            if (d < rmin || d > rmax * 1.2f) continue;
            if (!w.strip && Random.value < .35f) continue;   // the Strip gets the crowds
            path = wi; s = ss; return true;
        }
        return false;
    }
    public static int RandomEdgeNear(Vector3 p, float rmin, float rmax)
    {
        for (int tries = 0; tries < 30; tries++)
        {
            float a = Random.value * Mathf.PI * 2, r = Random.Range(rmin, rmax); var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
            var cand = GridNear(edgeGrid, 40, q, 40); if (cand.Count == 0) continue;
            int ei = cand[Random.Range(0, cand.Count)]; var e = edges[ei];
            if (!e.traffic || e.cls > 5 || e.len < 8 || !InBounds(e.pa, 0)) continue;
            if (e.cls == 4 && Random.value < .5f) continue;
            float d = Vector3.Distance(Flat(e.pa), Flat(p)); if (d < rmin || d > rmax * 1.2f) continue;
            return ei;
        }
        return -1;
    }
    public static bool RandomParking(Vector3 p, float rmin, float rmax, out Vector3 pos, out float yaw)
    {
        pos = Vector3.zero; yaw = 0;
        for (int tries = 0; tries < 40 && lots.Count > 0; tries++)
        {
            var l = lots[Random.Range(0, lots.Count)]; float d = Vector3.Distance(l.c, Flat(p)); if (d < rmin || d > rmax) continue;
            int t = Random.Range(0, l.tris.Count / 3) * 3; Vector2 a = l.p[l.tris[t]], b = l.p[l.tris[t + 1]], c = l.p[l.tris[t + 2]];
            float u = Random.value, v = Random.value; if (u + v > 1) { u = 1 - u; v = 1 - v; }
            var q = a + (b - a) * u + (c - a) * v; pos = new Vector3(q.x, .02f, q.y); yaw = l.yaw + (Random.value < .5f ? 90 : -90); return true;
        }
        return false;
    }
    // is this point on a sidewalk's ribbon (half its width: r)
    public static bool WalkOn(Vector3 p, float r)
    {
        foreach (int wi in GridNear(walkGrid, 50, p, 6)) { var w = walks[wi]; for (int i = 0; i + 1 < w.pts.Length; i++) { var a = w.pts[i]; var ab = Flat(w.pts[i + 1] - a); float t = Vector3.Dot(Flat(p - a), ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f); if (t < 0 || t > 1) continue; if (Flat(a + ab * t - p).sqrMagnitude < r * r) return true; } }
        return false;
    }
    public static bool OnRoad(float x, float z)
    {
        var p = new Vector3(x, 0, z); int e = NearestEdge(p, 20, false, 9, out _, out float d); return e >= 0 && d < edges[e].halfW;
    }
    public static void Clamp(ref Vector3 p) { if (Island) { p.x = Mathf.Clamp(p.x, -6300, 4800); p.z = Mathf.Clamp(p.z, -7800, 5950); return; } p.x = Mathf.Clamp(p.x, -BX - 600, BX + 600); p.z = Mathf.Clamp(p.z, -BZ - 600, BZ + 600); }
    static float StripX(float z)
    {
        if (stripLine.Count == 0) return 0; int lo = 0, hi = stripLine.Count - 1;
        while (hi - lo > 1) { int m = (lo + hi) / 2; if (stripLine[m].y < z) lo = m; else hi = m; }
        return stripLine[lo].x;
    }
    static string Pretty(string n)
    {
        if (string.IsNullOrEmpty(n)) return "";
        foreach (var pre in new[] { "North ", "South ", "East ", "West " }) if (n.StartsWith(pre)) { n = n.Substring(pre.Length); break; }
        return n.Replace(" Boulevard", " Blvd").Replace(" Avenue", " Ave").Replace(" Road", " Rd").Replace(" Drive", " Dr").Replace(" Street", " St").Replace(" Parkway", " Pkwy").Replace(" Lane", " Ln").Replace("Junior", "Jr");
    }
    public static string Location(Vector3 p, out string district)
    {
        string street = ""; int e = NearestEdge(p, 45, false, 9, out _, out _); if (e >= 0) street = Pretty(edges[e].name);
        float sx = StripX(p.z);
        if (!InBounds(p, 0)) district = "Clark County";
        else if (p.z > 2950) district = "Downtown";
        else if (p.z > 1550) district = "Arts District";
        else if (Mathf.Abs(p.x - sx) < 480) district = "The Strip";
        else if (p.x < sx) district = "West Strip";
        else district = "Paradise";
        return street;
    }

    // ------------------------------------------------------------------ UI helpers (world-space text)
    public static Image UIImage(Transform parent, string name, Material mat, Vector2 amin, Vector2 amax)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>(); img.material = mat;
        var rt = img.rectTransform; rt.anchorMin = amin; rt.anchorMax = amax; rt.offsetMin = rt.offsetMax = Vector2.zero;
        return img;
    }
    public static Text UIText(Transform parent, string s, Font f, int size, Material mat, TextAnchor anchor)
    {
        var go = new GameObject("text"); go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>(); t.font = f; t.fontSize = size; t.text = s; t.alignment = anchor; t.material = mat;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 2; t.resizeTextMaxSize = size; t.color = Color.white;
        var rt = t.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = new Vector2(2, 1); rt.offsetMax = new Vector2(-2, -1);
        return t;
    }
    // Small, sharp sign text (100 px per metre), e.g. fuel prices.
    public static void SmallSign(string txt, Color col, Vector3 pos, Vector3 face, float width, float height, int fontPx)
    {
        var go = new GameObject("Sign " + txt); go.transform.SetParent(root, false);
        go.transform.position = pos; go.transform.rotation = Quaternion.LookRotation(-face);
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(width * 100, height * 100); go.transform.localScale = Vector3.one * .01f;
        var mat = new Material(Shader.Find("UI/Default")); signMats.Add(mat);
        var t = UIText(go.transform, txt, display, fontPx, mat, TextAnchor.MiddleCenter); t.color = col; t.lineSpacing = .95f;
    }
    public static void Sign(string txt, Color col, Vector3 pos, Vector3 face, float width, float aspect = .2f, bool backing = false)
    {
        var go = new GameObject("Sign " + txt); go.transform.SetParent(root, false);
        go.transform.position = pos; go.transform.rotation = Quaternion.LookRotation(-face);
        var cv = go.AddComponent<Canvas>(); cv.renderMode = RenderMode.WorldSpace;
        var rt = go.GetComponent<RectTransform>(); rt.sizeDelta = new Vector2(width * 20, width * aspect * 20); go.transform.localScale = Vector3.one * .05f;
        var mat = new Material(Shader.Find("UI/Default")); signMats.Add(mat);
        if (backing) { var b = UIImage(go.transform, "back", mat, Vector2.zero, Vector2.one); b.color = new Color(.05f, .05f, .07f, .92f); }
        int fs = Mathf.Clamp((int)(width * aspect * 17), 12, 120);
        var glow = UIText(go.transform, txt, display, fs, mat, TextAnchor.MiddleCenter); glow.color = col;
        var o = glow.gameObject.AddComponent<Outline>(); o.effectColor = new Color(col.r, col.g, col.b, .6f); o.effectDistance = new Vector2(1.5f, -1.5f);
        var core = UIText(go.transform, txt, display, fs, mat, TextAnchor.MiddleCenter); core.color = Color.Lerp(col, Color.white, .75f);
    }
}
