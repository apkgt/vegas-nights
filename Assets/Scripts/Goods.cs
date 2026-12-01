using System.Collections.Generic;
using UnityEngine;

// Things you own that are not money, guns or cars: a ring, flowers, a watch ... counted by name and saved with the game.
public static class Goods
{
    static readonly Dictionary<string, int> have = new Dictionary<string, int>(); public static event System.Action changed;
    public static int Count(string id) => have.TryGetValue(id, out int n) ? n : 0; public static bool Has(string id) => Count(id) > 0; public static IEnumerable<KeyValuePair<string, int>> All => have;
    public static void Add(string id, int n = 1) { have[id] = Count(id) + n; if (have[id] <= 0) have.Remove(id); changed?.Invoke(); }
    public static bool Take(string id, int n = 1) { if (Count(id) < n) return false; Add(id, -n); return true; }
    public static void Init() { have.Clear(); Save.writing -= Write; Save.writing += Write; Save.reading -= Read; Save.reading += Read; }
    static void Write(SaveData d) { d.goods.Clear(); foreach (var k in have) d.goods.Add(k.Key + "=" + k.Value); }
    static void Read(SaveData d) { have.Clear(); foreach (var s in d.goods) { int i = s.LastIndexOf('='); if (i > 0 && int.TryParse(s.Substring(i + 1), out int n) && n > 0) have[s.Substring(0, i)] = n; } }
}
