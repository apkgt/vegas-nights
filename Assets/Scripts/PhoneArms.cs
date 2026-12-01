using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// Silver State Arms: one press and it is bought. Again-row, fill-up button, guns, rounds, armour, parts.
public class ArmsPage : StoreBase
{
    static readonly Color PAGEA = Hex("0c1018"), CARDA = Hex("161d29"), CARDA2 = Hex("20293a"), STEEL = Hex("c5d0e0"); public override Color Back => PAGEA; public override Color Accent => Arms.ACC; float t; string flash; float flashT; public override float Top => 88;
    static void Yes(string s) => Answer(Arms.NAME, s, Arms.ACC, "check"); static void No(string s) => Answer(Arms.NAME, s ?? "Not today.", RED, "cross");
    void Buy(Arms.Offer o) { if (Arms.Buy(o, out var why)) { flash = o.key; flashT = .5f; Yes(o.name + ": packed. A drone is on its way."); Dirty(); } else No(why); }
    public override bool Digit(char c) { if (c == '0') { Buy(Arms.Fill); return true; } int i = c - '1'; if (i < 0 || i >= Arms.recent.Count) return false; var o = Arms.Find(Arms.recent[i]); if (o != null) Buy(o); return true; }
    Color Card(string key) => flash == key && flashT > 0 ? Hex("2f5a46") : CARDA; static void Section(string s, ref float y) { Txt(s, 20, y + 6, 200, 12, FAINT, true); y += 26; }
    static void Img(Arms.Offer o, float x, float y, float w, float h) { Texture2D p = o.kind == "armor" ? StorePics.Armor(o.armor) : o.kind == "med" ? null : o.kind == "fill" ? null : StorePics.ArmsGun(o.gun); if (p) Pic(p, x, y, w, h); else { Box(x, y, w, h, Hex("10151d"), 0); if (o.kind == "med") L.Icon(PhoneArt.Good("medkit"), x + w / 2, y + h / 2, Mathf.Min(w, h) * .8f, Color.white); else Ico(o.kind == "fill" ? "plus" : o.kind == "armor" ? "shield" : "gun", x + w / 2, y + h / 2, Mathf.Min(w, h) * .5f, A(STEEL, .3f)); } }
    public override void Draw()
    {
        Fixed(true); Ico("star", 30, 60, 20, Arms.ACC); Txt("SILVER STATE ARMS", 46, 50, 172, 16, INK, true); Txt("one press, ten seconds", 46, 70, 180, 12, DIM); Right(Cash, W - 18, 52, 80, 16, GREEN, true); Fixed(false); float y = 4;
        if (Arms.Line != null) { Box(12, y, W - 24, 44, A(Arms.ACC, .18f), 14); Ico("send", 36, y + 22, 18, Arms.ACC); Txt("Your drone", 58, y + 5, 150, 14, INK, true); Txt(Arms.Line, 58, y + 23, 200, 13, Arms.ACC); y += 52; }
        // buy again
        if (Arms.recent.Count > 0) { Section("BUY AGAIN", ref y); float w = (W - 24 - 18) / 4; for (int i = 0; i < Arms.recent.Count; i++) { var o = Arms.Find(Arms.recent[i]); if (o == null) continue; float x = 12 + i * (w + 6); Box(x, y, w, 70, Card(o.key), 12); Img(o, x + 3, y + 3, w - 6, 38); Mid(D(o.price), x, y + 46, w, 13, G.money >= o.price ? Arms.ACC : FAINT, true); Item("r" + i, x, y, w, 70, 12, () => Buy(Arms.Find(o.key))); } y += 78; }
        { var f = Arms.Fill; bool on = !f.done; Box(12, y, W - 24, 50, on ? Arms.ACC : CARDA2, 15); Ico("plus", 38, y + 25, 18, on ? DARKB : DIM); Txt("Fill up everything", 60, y + 7, 150, 16, on ? DARKB : DIM, true); Txt(f.sub, 60, y + 28, 150, 12, on ? A(DARKB, .75f) : FAINT); if (on) Right(D(f.price), W - 28, y + 15, 90, 17, DARKB, true); Item("fill", 12, y, W - 24, 50, 15, () => Buy(Arms.Fill)); y += 58; }
        Section("GUNS", ref y); int n = 0; foreach (var g in Arms.Guns) { var o = Arms.GunOffer(g); float x = 12 + n % 2 * 147, yy = y + n / 2 * 130; if (Near(yy, 130)) { Box(x, yy, 141, 122, Card(o.key), 16); Img(o, x + 5, yy + 5, 131, 60); Txt(o.name, x + 10, yy + 68, 122, 14, INK, true); Txt(o.sub, x + 10, yy + 86, 124, 12, DIM); Txt(D(o.price), x + 10, yy + 101, 100, 14, G.money >= o.price ? Arms.ACC : FAINT, true); } Item(o.key, x, yy, 141, 122, 16, () => Buy(Arms.Find(o.key))); n++; } y += (n + 1) / 2 * 130;
        Section("ARMOUR AND FIRST AID", ref y); n = 0; foreach (var o in Arms.Armour) { float x = 12 + n % 2 * 147, yy = y + n / 2 * 130; var oo = o; if (Near(yy, 130)) { Box(x, yy, 141, 122, Card(o.key), 16); Img(o, x + 5, yy + 5, 131, 60); Txt(o.name, x + 10, yy + 68, 122, 14, INK, true); Txt(o.sub, x + 10, yy + 86, 124, 12, o.done ? GREEN : DIM); if (!o.done) Txt(D(o.price), x + 10, yy + 101, 100, 14, G.money >= o.price ? Arms.ACC : FAINT, true); else Ico("check", x + 18, yy + 109, 14, GREEN); } Item(o.key, x, yy, 141, 122, 16, () => Buy(Arms.Find(oo.key))); n++; } y += (n + 1) / 2 * 130;
        var ammo = Arms.Ammo; if (ammo.Count > 0) { Section("ROUNDS", ref y); foreach (var o in ammo) { var oo = o; Row(o, ref y); } }
        var parts = Arms.Parts; if (parts.Count > 0) { Section("PARTS", ref y); foreach (var o in parts) Row(o, ref y); } contentH = y + 8;
    }
    static readonly Color DARKB = Hex("0a1626");
    void Row(Arms.Offer o, ref float y) { if (Near(y, 48)) { Box(12, y, W - 24, 46, Card(o.key), 13); Img(o, 16, y + 4, 62, 38); Txt(o.name, 88, y + 6, 130, 14, INK, true); Txt(o.sub, 88, y + 25, 140, 12, o.done ? GREEN : DIM); if (!o.done) Right(D(o.price), W - 26, y + 14, 70, 15, G.money >= o.price ? Arms.ACC : FAINT, true); else Ico("check", W - 36, y + 23, 15, GREEN); } Item(o.key, 12, y, W - 24, 46, 13, () => Buy(Arms.Find(o.key))); y += 52; }
    public override void Tick(float dt) { base.Tick(dt); if (flashT > 0 && (flashT -= dt) <= 0) Dirty(); t += dt; if (t > .5f) { t = 0; if (Arms.Coming) Dirty(); } }
}
