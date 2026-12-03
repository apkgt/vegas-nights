using static PhoneUI;
using System.Collections.Generic;
using UnityEngine;

// Codes for the online stores. Most take something off a few orders; one is never printed anywhere and makes everything free, as often as you like.
public static class Promo
{
    const string SECRET = "ALLIN777"; static readonly Dictionary<string, (float off, int uses)> CODES = new Dictionary<string, (float, int)> { { "VEGAS10", (.10f, 10) }, { "NEON15", (.15f, 6) }, { "JACKPOT25", (.25f, 4) }, { "ROYAL40", (.40f, 2) }, { "HALFOFF", (.50f, 1) } };
    public static string Code { get; private set; } = ""; public static bool Free => Code == SECRET; static bool loaded;
    static int Used(string c) => PlayerPrefs.GetInt("promo.used." + c, 0); static void Load() { if (loaded) return; loaded = true; Code = Gfx.testing ? "" : PlayerPrefs.GetString("promo.code", ""); }
    public static float Off { get { Load(); return Free ? 1 : CODES.TryGetValue(Code, out var c) && Used(Code) < c.uses ? c.off : 0; } }
    public static int Left => Free ? 999 : CODES.TryGetValue(Code, out var c) ? Mathf.Max(0, c.uses - Used(Code)) : 0;
    // the price with the code that is on right now
    public static int Price(int p) => p <= 0 ? p : Free || Off >= 1 ? 0 : Mathf.Max(1, Mathf.RoundToInt(p * (1 - Off)));
    // shops you walk into, meetings, homes: only the secret code counts there
    public static int Cash(int p) { Load(); return Free ? 0 : p; }
    public static void Use() { Load(); if (Free || Off <= 0) return; PlayerPrefs.SetInt("promo.used." + Code, Used(Code) + 1); if (Left <= 0) Code = ""; Save(); }
    static void Save() { if (Gfx.testing) return; PlayerPrefs.SetString("promo.code", Code); PlayerPrefs.Save(); }
    public static bool Enter(string s, out string say)
    {
        Load(); s = (s ?? "").Trim().ToUpperInvariant(); if (s == SECRET) { Code = s; Save(); say = "Everything is free now."; return true; }
        if (!CODES.TryGetValue(s, out var c)) { say = "That code does not exist."; return false; } if (Used(s) >= c.uses) { say = "That code is used up."; return false; }
        Code = s; Save(); say = $"{c.off * 100:0}% off your next {Left} orders."; return true;
    }
    public static void Clear() { Load(); Code = ""; Save(); }
    public static void ForgetUses() { foreach (var k in CODES.Keys) PlayerPrefs.DeleteKey("promo.used." + k); }
    public static string Label { get { Load(); return Free ? "FREE" : Off > 0 ? $"-{Off * 100:0}%" : null; } }
}

// typing a code on the phone: big keys, so nothing you press drives the car
public class PromoPage : StoreBase
{
    string typed = ""; const string KEYS = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    public override void Draw()
    {
        Head("Discount codes"); float y = 4; Box(12, y, W - 24, 52, Store.CARDY2, 14); Mid(typed.Length > 0 ? typed : "type a code", 12, y + 13, W - 24, 22, typed.Length > 0 ? INK : FAINT, true); y += 58;
        Mid(Promo.Free ? "Everything is free" : Promo.Off > 0 ? $"{Promo.Code}: {Promo.Off * 100:0}% off, {Promo.Left} orders left" : "No code on", 12, y, W - 24, 14, Promo.Off > 0 ? GREEN : DIM); y += 26; float w = (W - 24 - 25) / 6f;
        for (int i = 0; i < KEYS.Length; i++) { char ch = KEYS[i]; Button("k" + ch, ch.ToString(), 12 + i % 6 * (w + 5), y + i / 6 * 47, w, 42, Store.CARDY2, () => { if (typed.Length < 12) typed += ch; Phone.Tap(); Dirty(); }, null, INK); }
        y += 6 * 47 + 6; float h = (W - 24 - 10) / 2f; Button("del", "Delete", 12, y, h, 46, Store.CARDY2, () => { if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); Phone.Tap(); Dirty(); }, null, INK); Button("ok", "Use it", 22 + h, y, h, 46, Store.ACC, () => { bool ok = Promo.Enter(typed, out var say); if (ok) { Good(say); typed = ""; } else Bad(say); Dirty(); }, null, DARK); y += 54;
        if (Promo.Off > 0) { Button("off", "Take the code off", 12, y, W - 24, 42, Store.CARDY, () => { Promo.Clear(); Phone.Tap(); Dirty(); }, null, DIM); y += 48; } contentH = y + 10;
    }
}