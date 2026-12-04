using UnityEngine;

// The island map on: the old city is kept as data (roads, pavements, shops, lamps, signals: traffic, people and missions run on it),
// but its buildings and ground are neither drawn nor solid. The island's own tiles take their place (IslandTiles).
public static partial class World
{
    public static bool Island => IslandTiles.On;
    public static void HideCity()
    {
        int hid = 0, off = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) { if (r.gameObject.layer == MapLayer || r.name.StartsWith("Mountains") || r.transform.IsChildOf(IslandTiles.Root)) continue; r.enabled = false; hid++; }
        foreach (var c in root.GetComponentsInChildren<Collider>(true))
        {
            if (c.transform.IsChildOf(IslandTiles.Root)) continue;
            // poles of street lamps, palms and traffic signals stay: those still stand on the island's pavements
            var n = c.name; if (n == "signal col" || n == "lamp col" || n == "palm col") continue;
            c.enabled = false; off++;
        }
        Debug.Log($"[ISLAND] old city hidden: {hid} renderers, {off} colliders off");
    }
}
