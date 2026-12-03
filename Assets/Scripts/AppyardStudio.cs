using System;
using System.Collections.Generic;
using UnityEngine;
using static PhoneUI;

// Design it yourself: every part of the app is your choice, and Byte only finishes it. Games: the style, the hero, the colour, the speed, the
// name. Apps and websites: a stack of blocks (headings, text, pictures, buttons, lists, polls, things to sell, tools) in the order you want.
public class StudioPage : YardBase
{
    public override void Draw()
    {
        Top1("Design it yourself"); float y = 4; Para("Choose what you make. You decide every part; Byte only finishes it.", 18, y, W - 36, 15, INK); y += 46;
        foreach (var (k, t, d, ic) in new[] { ("game", "A game", "Pick the kind of game, the hero, the colour, the speed and the name.", "star"), ("app", "An app", "Stack your own screen: buttons, lists, polls, pictures, tools.", "bag"), ("site", "A website", "Your page: a header, things to sell, text, reviews, pictures.", "pin") })
        { string kind = k; Box(12, y, W - 24, 96, Appyard.CARDY, 18); Ico(ic, 46, y + 48, 34, Appyard.ACC); Txt(t, 82, y + 14, 200, 20, INK, true); Para(d, 82, y + 42, W - 110, 13, DIM); Item("k" + k, 12, y, W - 24, 96, 18, () => Phone.Swap(new DesignPage(Studio.New(kind)))); y += 104; }
        contentH = y;
    }
}
public static class Studio
{
    public static readonly string[] HEROES = { "cat", "dog", "car", "ufo", "pizza", "heart", "star", "ghost", "bird", "robot" }, STYLES = { "snake", "flyer", "bricks", "runner", "shooter", "clicker" }, STYLE_NAMES = { "Snake", "Flying", "Brick breaker", "Runner", "Space shooter", "Clicker" };
    public static readonly (string key, string name)[] BLOCKS = { ("title", "Heading"), ("text", "Text"), ("hero", "Picture"), ("button", "Tap counter"), ("list", "To-do list"), ("poll", "Poll"), ("item", "Something to sell"), ("quote", "Review"), ("tool:calc", "Calculator"), ("tool:dice", "Dice"), ("tool:timer", "Stopwatch") };
    public static Appyard.App New(string kind) { var a = new Appyard.App { kind = kind, own = true, mine = true, maker = "You", seed = UnityEngine.Random.Range(1000, 900000), hue = UnityEngine.Random.Range(0, 12), hero = HEROES[UnityEngine.Random.Range(0, HEROES.Length)], level = 3, quality = 40 }; a.sub = kind == "game" ? "snake" : kind == "site" ? "own" : "own"; a.name = kind == "game" ? "My Game" : kind == "site" ? "My Website" : "My App"; if (kind == "app") { a.blocks.Add("title|My App"); a.blocks.Add("button|Tap me"); a.blocks.Add("list|First thing;Second thing;Third thing"); } else if (kind == "site") { a.blocks.Add("title|Welcome"); a.blocks.Add("text|Tell people who you are and what you do."); a.blocks.Add("item|Something good|10"); a.blocks.Add("quote|Best thing on the internet."); } return a; }
    public static string Start(string key) => key == "title" ? "title|New heading" : key == "text" ? "text|Write something here." : key == "hero" ? "hero|cat" : key == "button" ? "button|Tap me" : key == "list" ? "list|One;Two;Three" : key == "poll" ? "poll|Pizza or tacos?|Pizza|Tacos" : key == "item" ? "item|New thing|9" : key == "quote" ? "quote|Five stars." : key;
    public static string Name(string b) { string k = b.Split('|')[0]; foreach (var (key, n) in BLOCKS) if (key == k) return n; return k; }
    // Byte goes over your design: the more you made, and the more different the parts, the better it is
    public static int Finish(Appyard.App a)
    {
        var kinds = new HashSet<string>(); int text = 0; foreach (var b in a.blocks) { var p = b.Split('|'); kinds.Add(p[0]); for (int i = 1; i < p.Length; i++) text += p[i].Length; }
        int q = a.kind == "game" ? 52 + (a.name.Length > 3 && !a.name.StartsWith("My ") ? 8 : 0) + (a.level >= 3 && a.level <= 7 ? 8 : 0) + UnityEngine.Random.Range(0, 14) : 40 + Mathf.Min(30, kinds.Count * 6) + Mathf.Min(10, a.blocks.Count * 2) + Mathf.Min(8, text / 25) + (a.name.StartsWith("My ") ? 0 : 5) + UnityEngine.Random.Range(0, 8);
        a.quality = Mathf.Clamp(q, 30, 95); a.version++; if (!Appyard.all.Contains(a)) { Appyard.all.Add(a); Appyard.Made++; } Appyard.Save(); return a.quality;
    }
}
// the design table: a preview on top, every choice below it
public class DesignPage : YardBase
{
    readonly Appyard.App a; Mini prev; public DesignPage(Appyard.App x) { a = x; Fresh(); } void Fresh() { if (a.kind == "game") { prev = Mini.Make(a.sub); prev.Open(a.name, a.hero, a.seed, a.level, a.hue); } else prev = null; }
    public override void Tick(float dt) { if (prev != null) prev.Tick(dt, new Mini.In { x = (int)Mathf.Sign(Mathf.Sin(Time.time)), press = Time.frameCount % 50 == 0, up = Time.frameCount % 70 == 0 }); }
    void Row(ref float y, string label, string value, Action prevA, Action nextA, string key) { Box(12, y, W - 24, 50, Appyard.CARDY, 14); Txt(label, 24, y + 8, 100, 12, FAINT, true); Txt(value, 24, y + 24, 170, 16, INK, true); Button(key + "-", "<", W - 106, y + 8, 40, 34, Appyard.CARDY2, () => { prevA(); Fresh(); Phone.Tap(); Dirty(); }, null, INK); Button(key + "+", ">", W - 60, y + 8, 40, 34, Appyard.CARDY2, () => { nextA(); Fresh(); Phone.Tap(); Dirty(); }, null, INK); y += 56; }
    static int Wrap(int i, int n) => (i % n + n) % n;
    public override void Draw()
    {
        Top1(Fit(a.name, 22, 200, true)); float y = 2;
        if (prev != null) { float w = 150, h = w * Pix.PH / Pix.PW; Box(W / 2 - w / 2 - 2, y, w + 4, h + 4, Color.black, 8); Pic(prev.s.tex, W / 2 - w / 2, y + 2, w, h); y += h + 12; }
        Box(12, y, W - 24, 50, Appyard.CARDY, 14); Txt("NAME", 24, y + 8, 100, 12, FAINT, true); Txt(a.name, 24, y + 24, 200, 16, INK, true); Button("name", "Change", W - 106, y + 8, 86, 34, Appyard.CARDY2, () => Phone.Push(new TypePage("Name", a.name, 22, s => { if (s.Trim().Length > 0) a.name = s.Trim(); Fresh(); })), null, INK); y += 56;
        Box(12, y, W - 24, 58, Appyard.CARDY, 14); Txt("COLOUR", 24, y + 8, 100, 12, FAINT, true); for (int i = 0; i < 12; i++) { int h = i; float cx = 26 + i * 22.5f; Box(cx - 9, y + 26, 18, 18, Color.HSVToRGB(h / 12f, .62f, .95f), 9); if (a.hue == h) Box(cx - 3, y + 48, 6, 4, INK, 2); Item("hue" + h, cx - 11, y + 22, 22, 26, 11, () => { a.hue = h; Fresh(); Phone.Tap(); Dirty(); }); } y += 64;
        if (a.kind == "game")
        {
            int st = Array.IndexOf(Studio.STYLES, a.sub); Row(ref y, "KIND OF GAME", Studio.STYLE_NAMES[Mathf.Max(0, st)], () => a.sub = Studio.STYLES[Wrap(st - 1, 6)], () => a.sub = Studio.STYLES[Wrap(st + 1, 6)], "style");
            int he = Array.IndexOf(Studio.HEROES, a.hero); Row(ref y, "HERO", char.ToUpper(a.hero[0]) + a.hero.Substring(1), () => a.hero = Studio.HEROES[Wrap(he - 1, 10)], () => a.hero = Studio.HEROES[Wrap(he + 1, 10)], "hero");
            Row(ref y, "SPEED", a.level + " of 9", () => a.level = Mathf.Max(1, a.level - 1), () => a.level = Mathf.Min(9, a.level + 1), "speed");
        }
        else
        {
            Txt(a.kind == "site" ? "YOUR PAGE, TOP TO BOTTOM" : "YOUR SCREEN, TOP TO BOTTOM", 20, y, 260, 12, FAINT, true); y += 20;
            for (int i = 0; i < a.blocks.Count; i++)
            {
                int k = i; var p = a.blocks[i].Split('|'); Box(12, y, W - 24, 58, Appyard.CARDY, 14); Txt(Studio.Name(a.blocks[i]).ToUpper(), 24, y + 8, 150, 11, Appyard.ACC, true); Txt(p.Length > 1 ? p[1].Replace(";", ", ") : "", 24, y + 26, 150, 14, INK); float bx = W - 170;
                if (p.Length > 1) Button("e" + i, "Edit", bx, y + 12, 50, 34, Appyard.CARDY2, () => Edit(k), null, INK); Button("u" + i, "^", bx + 56, y + 12, 34, 34, Appyard.CARDY2, () => { if (k > 0) { var t = a.blocks[k]; a.blocks[k] = a.blocks[k - 1]; a.blocks[k - 1] = t; } Phone.Tap(); Dirty(); }, null, INK); Button("x" + i, "X", bx + 96, y + 12, 34, 34, Appyard.CARDY2, () => { a.blocks.RemoveAt(k); Phone.Tap(); Dirty(); }, null, RED); y += 64;
            }
            Button("add", "Add a part", 12, y, W - 24, 46, Appyard.CARDY2, () => Phone.Push(new PartsPage(a)), null, INK); y += 54; Button("look", "Try it", 12, y, W - 24, 44, Appyard.CARDY, () => Phone.Push(new OwnPage(a)), null, DIM); y += 52;
        }
        Button("finish", $"Byte, finish it  ${Appyard.CREDIT}", 12, y, W - 24, 54, Appyard.ACC, Finish, null, INK2); y += 64; contentH = y;
    }
    void Edit(int k)
    {
        var p = a.blocks[k].Split('|'); string key = p[0];
        if (key == "hero") { int h = Array.IndexOf(Studio.HEROES, p[1]); a.blocks[k] = "hero|" + Studio.HEROES[Wrap(h + 1, 10)]; Phone.Tap(); Dirty(); return; }
        string label = key == "list" ? "Items, split with commas" : key == "poll" ? "Question, then answers, split with commas" : key == "item" ? "Name, then price" : "Text"; string cur = key == "list" ? p[1].Replace(";", ", ") : key == "poll" ? string.Join(", ", p, 1, p.Length - 1) : key == "item" ? p[1] + ", " + p[2] : p[1];
        Phone.Push(new TypePage(label, cur, key == "text" || key == "quote" ? 120 : 60, s =>
        {
            var parts = new List<string>(); foreach (var x in s.Split(',')) if (x.Trim().Length > 0) parts.Add(x.Trim().Replace("|", " ").Replace(";", " "));
            if (parts.Count == 0) return; if (key == "list") a.blocks[k] = "list|" + string.Join(";", parts); else if (key == "poll") { while (parts.Count < 3) parts.Add(parts.Count == 1 ? "Yes" : "No"); a.blocks[k] = "poll|" + string.Join("|", parts.GetRange(0, Mathf.Min(5, parts.Count))); } else if (key == "item") { int price = 9; if (parts.Count > 1) int.TryParse(new string(Array.FindAll(parts[1].ToCharArray(), char.IsDigit)), out price); a.blocks[k] = "item|" + parts[0] + "|" + Mathf.Clamp(price, 0, 9999); } else a.blocks[k] = key + "|" + s.Trim().Replace("|", " ");
        }));
    }
    void Finish() { int c = Promo.Cash(Appyard.CREDIT); if (G.money < c) { Say($"Credits are ${c}.", false); return; } G.money -= c; if (c > 0) PhoneWallet.Note("Byte credits", -c); int q = Studio.Finish(a); Sfx.Play(Sfx.Chime, .5f, 1.2f); Say($"Byte checked every part. Quality {q} of 100."); Phone.Swap(new AppPage(a)); }
}
public class PartsPage : YardBase
{
    readonly Appyard.App a; public PartsPage(Appyard.App x) { a = x; }
    public override void Draw() { Top1("Add a part"); float y = 4; foreach (var (k, n) in Studio.BLOCKS) { string key = k; if (a.kind == "site" && key.StartsWith("tool")) continue; Box(12, y, W - 24, 46, Appyard.CARDY, 14); Txt(n, 26, y + 13, 220, 16, INK, true); Item("p" + k, 12, y, W - 24, 46, 14, () => { if (a.blocks.Count >= 12) { Say("Twelve parts is the most.", false); return; } a.blocks.Add(Studio.Start(key)); Phone.Pop(); }); y += 52; } contentH = y; }
}
// typing with the real keyboard, like on a computer: while it is on, the game does not see the keys (no walking, no map, no fast time)
public static class PhoneType
{
    static Game G => Game.I; public static readonly NetText box = new NetText(); public static bool On => box.on; public static bool Busy => box.on || freeF >= 0; static Action<string> done; static Action quit; static bool was; static int startF, freeF = -1;
    public static void Begin(string s, int max, Action<string> d, Action cancel = null) { if (On) box.End(); box.max = max; box.allow = c => c != '|' && c != ';'; box.Begin(s); done = d; quit = cancel; if (freeF < 0) was = G.menu; freeF = -1; G.menu = true; startF = Time.frameCount; PhoneUI.Dirty(); }
    public static void Stop() { if (!On) return; box.End(); freeF = Time.frameCount + 1; PhoneUI.Dirty(); }
    public static void Tick()
    {
        if (freeF >= 0 && Time.frameCount >= freeF) { freeF = -1; G.menu = was; } if (!On) return; if (!Phone.IsOpen) { Stop(); return; } box.Tick(); var k = UnityEngine.InputSystem.Keyboard.current; if (k != null && Time.frameCount > startF + 1)
        { if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) { var t = box.text; Stop(); done?.Invoke(t); } else if (k.escapeKey.wasPressedThisFrame) { Stop(); quit?.Invoke(); } }
        if (Time.frameCount % 15 == 0 || k != null && k.anyKey.wasPressedThisFrame) PhoneUI.Dirty();
    }
    // the box on the page: what is typed, a blinking line, and how to finish
    public static float Field(string key, string empty, float y, int size, Action begin)
    {
        bool on = On; string t = on ? box.text : null; float h = Mathf.Max(60, Tall((t ?? "") + "|", size, W - 48) + 26); Box(12, y, W - 24, h, on ? Appyard.CARDY2 : Appyard.CARDY, 14); if (on) Box(12, y + h - 3, W - 24, 3, Appyard.ACC, 2);
        Para(on ? t + ((int)(Time.unscaledTime * 2) % 2 == 0 ? "|" : " ") : empty, 22, y + 12, W - 44, size, on || empty.Length > 0 && !empty.StartsWith("Click") ? INK : FAINT); Item(key, 12, y, W - 24, h, 14, begin);
        Mid(on ? "Type on your keyboard.  Enter: done.  Esc: stop." : "Click here to type.", 12, y + h + 6, W - 24, 12, on ? Appyard.ACC : DIM); return h + 26;
    }
}
public class PhoneTypeHost : MonoBehaviour { void Update() => PhoneType.Tick(); }
// a name or a text: typed, then Enter
public class TypePage : YardBase
{
    readonly string label; string typed; readonly int max; readonly Action<string> done; bool began;
    public TypePage(string l, string start, int m, Action<string> d) { label = l; typed = start ?? ""; max = m; done = d; }
    void Begin() => PhoneType.Begin(typed, max, s => { typed = s; done?.Invoke(s); Phone.Pop(); }, () => Phone.Pop());
    public override void Leave() { PhoneType.Stop(); }
    public override void Draw() { if (!began) { began = true; Begin(); } Top1(label); float y = 6; y += PhoneType.Field("field", typed.Length > 0 ? typed : "Click here to type.", y, 18, Begin); Button("ok", "Done", 12, y + 6, W - 24, 50, Appyard.ACC, () => { string s = PhoneType.On ? PhoneType.box.text : typed; PhoneType.Stop(); done?.Invoke(s); Phone.Pop(); }, null, INK2); contentH = y + 70; }
    public string Text => PhoneType.On ? PhoneType.box.text : typed;
}
// what you made, working: every block does its job
public class OwnPage : YardBase
{
    readonly Appyard.App a; readonly Dictionary<int, int> taps = new Dictionary<int, int>(); readonly HashSet<string> done = new HashSet<string>(); readonly Dictionary<int, int> vote = new Dictionary<int, int>(); int cart, spent; readonly Dictionary<int, Pix> pics = new Dictionary<int, Pix>();
    public OwnPage(Appyard.App x) { a = x; } public override Color Back => a.kind == "site" ? Hex("f4f2ee") : Appyard.PAGE; public static int Drawn;
    public override void Draw()
    {
        bool site = a.kind == "site"; var c = a.Color; Color ink = site ? Hex("1c1b22") : INK, dim = site ? Hex("66636f") : DIM, card = site ? Color.white : Appyard.CARDY; Fixed(true); if (site) Box(0, 44, W, 46, c); Ico("back", 24, 67, 17, site ? Hex("1c1b22") : DIM); Txt(Fit(a.name, 20, 170, true), 42, 55, 170, 20, site ? Hex("1c1b22") : INK, true); if (cart > 0) Right($"Cart {cart}  ${spent}", W - 14, 58, 110, 14, site ? Hex("1c1b22") : GREEN, true); Fixed(false); float y = 4;
        for (int i = 0; i < a.blocks.Count; i++)
        {
            int k = i; var p = a.blocks[i].Split('|'); switch (p[0])
            {
                case "title": y += 6; y += Para(p[1], 18, y, W - 36, 26, site ? Color.Lerp(c, Hex("1c1b22"), .45f) : c, true) + 10; break;
                case "text": y += Para(p[1], 18, y, W - 36, 15, dim) + 12; break;
                case "hero": { if (!pics.TryGetValue(k, out var px)) { px = new Pix(); px.Clear(new Color32(0, 0, 0, 0)); px.Hero(p[1], 20, 43, c, 8); px.Show(); pics[k] = px; } Box(12, y, W - 24, 160, A(c, .18f), 18); Pic(px.tex, W / 2 - 52, y - 32, 104, 150); y += 168; break; }
                case "button": { taps.TryGetValue(k, out int n); Button("b" + k, n > 0 ? $"{p[1]}  ({n})" : p[1], 12, y, W - 24, 52, c, () => { taps[k] = n + 1; Phone.Tap(); Dirty(); }, null, INK2); y += 60; break; }
                case "list": foreach (var it in p[1].Split(';')) { string key = k + it; bool on = done.Contains(key); Box(12, y, W - 24, 46, card, 13); Box(24, y + 12, 22, 22, on ? c : A(c, .25f), 7); if (on) Ico("check", 35, y + 23, 13, INK2); Txt(it, 58, y + 13, W - 86, 15, on ? dim : ink); Item("l" + key, 12, y, W - 24, 46, 13, () => { if (!done.Remove(key)) done.Add(key); Phone.Tap(); Dirty(); }); y += 51; } y += 6; break;
                case "poll": { Box(12, y, W - 24, 34 + (p.Length - 2) * 44, card, 16); Txt(p[1], 24, y + 10, W - 48, 16, ink, true); y += 38; int total = 0; for (int q = 2; q < p.Length; q++) { vote.TryGetValue(k * 10 + q, out int v); total += v; } for (int q = 2; q < p.Length; q++) { int qq = q; vote.TryGetValue(k * 10 + q, out int v); float f = total > 0 ? v / (float)total : 0; Box(20, y, W - 40, 36, A(c, .15f), 10); Box(20, y, (W - 40) * f, 36, A(c, .55f), 10); Txt(p[q], 32, y + 9, 180, 15, ink); if (total > 0) Right(Mathf.RoundToInt(f * 100) + "%", W - 30, y + 9, 60, 15, ink, true); Item("v" + k + q, 20, y, W - 40, 36, 10, () => { vote.TryGetValue(k * 10 + qq, out int n2); vote[k * 10 + qq] = n2 + 1; Phone.Tap(); Dirty(); }); y += 44; } y += 10; break; }
                case "item": { int price = p.Length > 2 && int.TryParse(p[2], out var pr) ? pr : 0; Box(12, y, W - 24, 58, card, 14); Box(22, y + 9, 40, 40, A(c, .7f), 10); Txt(p[1], 74, y + 11, 150, 16, ink, true); Txt(price > 0 ? "$" + price : "free", 74, y + 32, 100, 14, dim); Button("buy" + k, "Add", W - 86, y + 12, 64, 34, c, () => { cart++; spent += price; Phone.Tap(); Dirty(); }, null, INK2); y += 64; break; }
                case "quote": Box(12, y, W - 24, 10 + Tall(p[1], 15, W - 52) + 24, A(c, .2f), 14); Txt("*****", 24, y + 8, 100, 13, GOLD, true); y += 26; y += Para(p[1], 24, y, W - 52, 15, ink) + 14; break;
                case "tool:calc": case "tool:dice": case "tool:timer": { string sub = p[0].Substring(5); Button("t" + k, sub == "calc" ? "Calculator" : sub == "dice" ? "Dice" : "Stopwatch", 12, y, W - 24, 48, Appyard.CARDY2, () => Phone.Push(new ToolPage(new Appyard.App { name = a.name, sub = sub, hue = a.hue, seed = a.seed })), "bag", INK); y += 56; break; }
            }
        }
        if (site) { Box(0, y + 6, W, 64, Hex("1c1b22")); Mid("Made by you with Appyard", 10, y + 28, W - 20, 13, Color.white); y += 70; } contentH = y + 6; Drawn++;
    }
}
