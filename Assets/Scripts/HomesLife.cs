using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Living there: the door, the lift, the bed, the wardrobe, the safe, the fridge, the shower, the radio and the television.
public static partial class Homes
{
    // ------------------------------------------------------------------ a small menu in the shop panel
    class Row { public string text; public System.Action act; public System.Action<int> side; }
    static List<Row> rows; static int sel, mFrame; static string mTitle, mNote = ""; static Color mCol; static System.Action mBuild; public static bool MenuOpen => rows != null; public static string MenuTitle => rows != null ? mTitle : null; public static int MenuRows => rows == null ? 0 : rows.Count; public static string MenuText(int i) => rows != null && i < rows.Count ? rows[i].text : null;
    static void Menu(string title, Color c, System.Action build, string note = "") { mTitle = title; mCol = c; mBuild = build; sel = 0; mNote = note; mFrame = Time.frameCount; rows = new List<Row>(); build(); G.SetMenu(true); Sfx.Play(Sfx.Click, .5f); Draw(); }
    static void Add(string text, System.Action act, System.Action<int> side = null) => rows.Add(new Row { text = text, act = act, side = side });
    static void Redo(string note = null) { if (rows == null) return; if (note != null) mNote = note; rows.Clear(); mBuild(); sel = Mathf.Clamp(sel, 0, rows.Count - 1); Draw(); }
    static void Draw() { var l = new List<string>(); foreach (var r in rows) l.Add(r.text); G.hud.ShowMenu(mTitle.ToUpper(), mCol, l, sel, mNote, $"Cash ${G.money:N0}     Up/Down choose · Left/Right change · Enter ok · Esc leave"); }
    public static void CloseMenu() { if (rows == null) return; rows = null; if (G && G.hud && G.menu) G.SetMenu(false); }
    static readonly Key[] KEYS = { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.Enter, Key.Escape, Key.W, Key.S, Key.A, Key.D, Key.Space, Key.NumpadEnter, Key.Backspace, Key.E };
    static void MenuTick() { if (!G.menu || G.busy) { rows = null; return; } var k = Keyboard.current; if (k == null || Time.frameCount == mFrame) return; foreach (var q in KEYS) if (k[q].wasPressedThisFrame) { Press(q); return; } }
    public static void Press(Key k)
    {
        if (rows == null || rows.Count == 0) return; switch (k)
        {
            case Key.UpArrow: case Key.W: sel = (sel - 1 + rows.Count) % rows.Count; Sfx.Play(Sfx.Click, .45f); Draw(); break; case Key.DownArrow: case Key.S: sel = (sel + 1) % rows.Count; Sfx.Play(Sfx.Click, .45f); Draw(); break;
            case Key.LeftArrow: case Key.A: case Key.RightArrow: case Key.D: if (rows[sel].side != null) { rows[sel].side(k == Key.LeftArrow || k == Key.A ? -1 : 1); Sfx.Play(Sfx.Click, .45f); Redo(); } break;
            case Key.Enter: case Key.NumpadEnter: case Key.Space: rows[sel].act?.Invoke(); break; default: CloseMenu(); break;
        }
    }

    // ------------------------------------------------------------------ what is in reach
    static bool scene;      // asleep, under the shower, in the lift
    static void Life(float dt)
    {
        if (!Robbery.OnFoot || G.menu || G.mapOpen || G.hud.Talking) return; var p = G.player.transform.position; if (At == null) { AtDoor(p); return; } var h = At; var b = h.body;
        if (!h.owned) { prompt = $"This is somebody else's place. {h.name} is for sale:  <b>${h.price:N0}</b>"; if (Flat(p, h.pos) < 2.2f && !h.Roof) { prompt += "      <b>E</b>"; if (eDown) Offer(h); } return; }
        string best = null; float bd = 1; Vector3 at = Vector3.zero; void Try(string kind, Vector3 q, float r) { if (Mathf.Abs(q.y - p.y) > 1.6f) return; float d = Flat(q, p) / r; if (d < bd) { bd = d; best = kind; at = q; } }
        foreach (var m in b.d.marks) switch (m.name) { case "bed": case "wardrobe": case "safe": case "fridge": Try(m.name, b.t.TransformPoint(m.p), 1.05f); break; case "shower": case "radio": case "lift": Try(m.name, b.t.TransformPoint(m.p), 1.15f); break; case "sofa": Try("tv", b.t.TransformPoint(m.p), 1.3f); break; } foreach (var v in b.tvs) { var f = v.t.position + v.t.forward * .9f; f.y = p.y; Try("tv", f, 1.2f); }
        if (best == null) return; string E = "Press <b>E</b> ";
        switch (best)
        {
            case "bed": prompt = E + "to sleep"; if (eDown) BedMenu(h); break;
            case "wardrobe": prompt = E + "to change clothes"; if (eDown) ClothesMenu(); break;
            case "safe": prompt = E + $"to open the safe  (<b>${h.safe:N0}</b>)"; if (eDown) SafeMenu(h); break;
            case "fridge": prompt = h.snacks > 0 ? E + "to eat something" : "The fridge is empty for now"; if (eDown) Eat(h); break;
            case "shower": prompt = E + "to take a shower"; if (eDown) G.StartCoroutine(Shower(h)); break;
            case "lift": prompt = E + "to take the lift down"; if (eDown) G.StartCoroutine(Lift(h, false)); break;
            case "radio": { bool mine = radioAt == b; int st = mine ? station : -1; prompt = E + (st < 0 ? "to turn on the radio" : st < HomeRadio.NAMES.Length - 1 ? $"for the next station      <b>{HomeRadio.NAMES[st]}</b>" : $"to turn it off      <b>{HomeRadio.NAMES[st]}</b>"); if (eDown) Radio(b, st + 1 >= HomeRadio.NAMES.Length ? -1 : st + 1); break; }
            case "tv": { if (b.tvs.Count == 0) break; HomeTv tv = b.tvs[0]; foreach (var v in b.tvs) if ((v.t.position - p).sqrMagnitude < (tv.t.position - p).sqrMagnitude) tv = v; bool last = tv.channel >= HomeTv.NAMES.Length - 1; prompt = E + (!tv.On ? "to turn on the TV" : last ? $"to turn it off      <b>{HomeTv.NAMES[tv.channel]}</b>" : $"for the next channel      <b>{HomeTv.NAMES[tv.channel]}</b>"); if (eDown) { Sfx.Play(Sfx.Click, .6f); if (!tv.On) tv.Set(true, 0); else if (last) tv.Set(false); else tv.Set(true, tv.channel + 1); } break; }
        }
    }
    static void AtDoor(Vector3 p)
    {
        foreach (var h in all)
        {
            if (Flat(p, h.pos) > 2.0f || Mathf.Abs(p.y - h.pos.y) > 1.6f) continue; if (h.owned) { if (h.Roof) { prompt = "Press <b>E</b> to take the lift up"; if (eDown) G.StartCoroutine(Lift(h, true)); } return; }
            prompt = $"{h.name} is not yours yet:  <b>${h.price:N0}</b>      Press <b>E</b>"; if (eDown) Offer(h); return;
        }
    }
    // ------------------------------------------------------------------ the door
    public static void Offer(Home h) => Menu(h.name, WARM, () =>
    {
        Add($"Buy it   <color=#7dffa8>${h.price:N0}</color>", () => { if (!Buy(h, out var why)) { Sfx.Play(Sfx.Click, .6f, .7f); Redo(why); return; } CloseMenu(); if (Main != h) Ask(h); }); Add("Show it on the map", () => { CloseMenu(); Gps.Set(h.door); }); Add("Not now", CloseMenu);
    }, $"{h.text}\n{h.area} · {(h.beds == 1 ? "1 bed" : h.beds + " beds")}");
    static void Ask(Home h) => Menu("Live here?", MINT, () => { Add("Make it my main home", () => { Main = h; CloseMenu(); G.hud.Toast("YOU LIVE AT " + h.name.ToUpper() + " NOW", MINT); G.HomeSave(); }); Add($"Keep living at {(Main != null ? Main.name : "the old place")}", CloseMenu); }, "Your main home is where you wake up, and where somebody who moves in with you lives.");
    static IEnumerator Lift(Home h, bool up)
    {
        scene = true; var pl = G.player; pl.Hold(2.2f); Sfx.At(Sfx.Chime, pl.transform.position + Vector3.up * 1.5f, .5f, 1.1f, 20); G.hud.NpcFade(1, .5f); yield return new WaitForSeconds(.62f); if (G.busy) { G.hud.NpcFade(0, .4f); scene = false; yield break; }
        if (up) { h.body.Finish(); pl.Teleport(h.body.P("in") + Vector3.up * .05f, h.body.Yaw("in")); G.rig.yaw = h.body.Yaw("in"); } else { pl.Teleport(h.door + Vector3.up * .05f, h.doorYaw + 180); G.rig.yaw = h.doorYaw + 180; } G.rig.pitch = 10; yield return new WaitForSeconds(.55f); Sfx.At(Sfx.Chime, pl.transform.position + Vector3.up * 1.5f, .5f, 1.35f, 20); G.hud.NpcFade(0, .6f); scene = false;
    }

    // ------------------------------------------------------------------ sleep
    static int hours = 8; public static float Slept { get; private set; }
    static string Clock(float t) { t = Mathf.Repeat(t, 24); int h = (int)t; return $"{(h % 12 == 0 ? 12 : h % 12)}:{(int)((t - h) * 60):00} {(h < 12 ? "AM" : "PM")}"; }
    static void BedMenu(Home h)
    {
        if (G.wanted > 0) { G.hud.Toast("NOT WITH THE POLICE LOOKING FOR YOU", new Color(1, .5f, .45f)); return; } if (Aliens.Active || Robbery.job != null) { G.hud.Toast("NOT NOW", new Color(1, .5f, .45f)); return; }
        Menu("Go to sleep", new Color(.62f, .74f, 1f), () => { Add($"Sleep   <color=#ffd27a>< {hours} h ></color>   until {Clock(G.timeOfDay + hours)}", () => Sleep(h, hours), d => hours = (hours - 1 + d + 12) % 12 + 1); Add("Until the morning   7:00 AM", () => Sleep(h, Mathf.Repeat(7 - G.timeOfDay, 24))); Add("Until the evening   7:00 PM", () => Sleep(h, Mathf.Repeat(19 - G.timeOfDay, 24))); Add("Not tired", CloseMenu); }, "Sleep heals you and saves the game. Left and right choose the hours.");
    }
    public static void Sleep(Home h, float n) { if (scene || h == null || !h.owned) return; CloseMenu(); G.StartCoroutine(SleepRun(h, Mathf.Max(.5f, n))); }
    static IEnumerator SleepRun(Home h, float n)
    {
        scene = true; var pl = G.player; var b = h.body; var rig = G.rig; float was = G.health; pl.Hold(12); pl.Select(Gun.Fists); pl.armed.Show(false); Vector3 lie = b.P("lie"), foot = Quaternion.Euler(0, b.Yaw("lie"), 0) * Vector3.forward, side = b.P("bed"); pl.cc.enabled = false; pl.transform.SetPositionAndRotation(lie, Quaternion.LookRotation(Vector3.up, -foot)); pl.body.crouch = false; pl.body.Play("Idle", 0);
        var look = lie - foot * 1.1f + Vector3.up * .05f; var from = side + Vector3.up * 1.55f + foot * .35f; rig.overrideOn = true; rig.ovFov = 52; bool ok = true; for (float t = 0; t < 1.9f; t += Time.deltaTime) { if (G.busy) { ok = false; break; } rig.ovPos = Vector3.Lerp(from, from + Vector3.up * .18f, t / 1.9f); rig.ovLook = look; pl.Hold(1); if (t > .7f) G.hud.NpcFade(1, 1.1f); yield return null; }
        if (ok)
        {
            G.HomeSkip(n); Slept = n; G.health = Mathf.Min(100, Mathf.Max(G.health, was) + n * 15); h.snacks = Mathf.Min(SNACKS, h.snacks + (int)(n / 2)); pl.sprintBoost = Mathf.Max(pl.sprintBoost, n >= 6 ? 45 : 0); foreach (var r in Robbery.places) if (r.cooldown > 0) r.cooldown = Mathf.Max(.01f, r.cooldown - n * 60); G.HomeSave(); Bus.Emit("home.slept", n); for (float t = 0; t < .9f; t += Time.deltaTime) { pl.Hold(1); yield return null; }
        }
        rig.overrideOn = false; rig.ovFov = 60; if (!G.busy) { pl.Teleport(side + Vector3.up * .05f, b.Yaw("bed") + 180); rig.yaw = b.Yaw("bed") + 180; rig.pitch = 12; pl.Hold(.7f); } else pl.cc.enabled = !pl.IsDown; G.hud.NpcFade(0, 1.2f); if (ok) G.hud.Toast($"{(G.timeOfDay < 5 || G.timeOfDay > 21 ? "IT IS LATE" : G.timeOfDay < 12 ? "GOOD MORNING" : G.timeOfDay < 18 ? "GOOD AFTERNOON" : "GOOD EVENING")}   {Clock(G.timeOfDay)}", WARM); scene = false;
    }

    // ------------------------------------------------------------------ clothes: what you bought at Threads hangs here; the rest of their list can be ordered
    public class Fit { public string name, shirt, pants, shoes; public int price; public Fit(string n, int p, string a, string b, string c) { name = n; price = p; shirt = a; pants = b; shoes = c; } }
    public static readonly List<Fit> Outfits = new List<Fit> { new Fit("Strip Casual", 80, "f3efe6", "c9b28a", "6b4a2f"), new Fit("High Roller", 350, "151517", "1a1a1d", "0b0b0b"), new Fit("Desert Rat", 60, "6b7044", "c2a57a", "5a4632"), new Fit("Neon Nights", 120, "ff3f8e", "f2f0ea", "f2f0ea"), new Fit("Blue Collar", 45, "1e2f55", "3b5c8a", "2b2118"), new Fit("Showman", 500, "d9a520", "111111", "0b0b0b"), new Fit("Track Suit", 90, "b3121e", "b3121e", "f2f2f2"), new Fit("Pool Party", 70, "37c6c0", "f4d35e", "f2f2f2") };
    static readonly (string name, string col)[] HAIR = { ("as it grows", null), ("platinum", "e8dcc0"), ("jet black", "0c0a09"), ("copper", "a0461e") }; static readonly HashSet<string> outfits = new HashSet<string>(); static bool worn; static int hairI;
    public static void Wear(Fit f) { var o = G.player.outfit; if (f == null) { var s = Outfit.Hero(); o.shirt = s.shirt; o.pants = s.pants; o.shoes = s.shoes; } else { o.shirt = Col(f.shirt); o.pants = Col(f.pants); o.shoes = Col(f.shoes); } G.player.outfit = o; G.player.body.SetOutfit(o); worn = true; Sfx.Play(Sfx.Click, .6f, .8f); }
    static void ClothesMenu()
    {
        G.rig.yaw = G.player.transform.eulerAngles.y + 180; G.rig.pitch = 8;
        Menu("Wardrobe", new Color(1f, .62f, .8f), () =>
        {
            Add("The clothes I came in", () => { Wear(null); Redo("Comfortable."); }); foreach (var f in Outfits) { var x = f; bool mine = outfits.Contains(x.name); Add(mine ? x.name : $"{x.name}   <color=#7dffa8>${x.price:N0}</color>", () => { if (!outfits.Contains(x.name)) { if (G.money < x.price) { Redo("Not enough cash."); return; } G.money -= x.price; outfits.Add(x.name); Sfx.Play(Sfx.Cash, .6f); Wear(x); Redo("Delivered to your door. Yours from now on."); } else { Wear(x); Redo("Looking sharp."); } }); }
            Add($"Hair   <color=#ffd27a>< {HAIR[hairI].name} ></color>", null, d => { hairI = (hairI + d + HAIR.Length) % HAIR.Length; var o = G.player.outfit; o.hair = HAIR[hairI].col == null ? Outfit.Hero().hair : Col(HAIR[hairI].col); G.player.outfit = o; G.player.body.SetOutfit(o); worn = true; }); Add("Done", CloseMenu);
        }, "Everything you bought at Threads hangs here. The rest can be ordered.");
    }

    // ------------------------------------------------------------------ the safe, with the papers of the home in it
    static readonly int[] AMOUNTS = { 100, 500, 1000, 5000, 10000, 50000, -1 }; static int amt = 2;
    static int Sum(int have) => AMOUNTS[amt] < 0 ? have : Mathf.Min(AMOUNTS[amt], have);
    public static int PutIn(Home h, int n) { n = Mathf.Clamp(n, 0, G.money); G.money -= n; h.safe += n; return n; } public static int TakeOut(Home h, int n) { n = Mathf.Clamp(n, 0, h.safe); h.safe -= n; G.money += n; return n; }
    static void SafeMenu(Home h) => Menu("Safe", new Color(1f, .82f, .48f), () =>
    {
        Add($"Amount   <color=#ffd27a>< {(AMOUNTS[amt] < 0 ? "everything" : "$" + AMOUNTS[amt].ToString("N0"))} ></color>", null, d => amt = (amt + d + AMOUNTS.Length) % AMOUNTS.Length); Add("Put it in", () => { int n = PutIn(h, Sum(G.money)); if (n > 0) Sfx.Play(Sfx.Cash, .6f); Redo((n > 0 ? $"<b>${n:N0} put away.</b> " : "You have no cash on you. ") + Note(h)); G.HomeSave(); }); Add("Take it out", () => { int n = TakeOut(h, Sum(h.safe)); if (n > 0) Sfx.Play(Sfx.Cash, .6f); Redo((n > 0 ? $"<b>${n:N0} in your pocket.</b> " : "The safe is empty. ") + Note(h)); G.HomeSave(); });
        if (Main != h) Add("Papers: make this my main home", () => { Main = h; Redo("You live here now. " + Note(h)); G.HomeSave(); }); Add($"Papers: sell this home   <color=#7dffa8>${h.Worth:N0}</color>", () => SellMenu(h)); Add("Close it", CloseMenu);
    }, Note(h));
    static string Note(Home h) => $"In the safe: <b>${h.safe:N0}</b>. Nobody can take it from you here, whatever happens outside.{(Main == h ? " This is your main home." : "")}";
    static void SellMenu(Home h) => Menu("Sell " + h.name + "?", new Color(1f, .55f, .5f), () => { Add("No, keep it", CloseMenu); Add($"Sell it for ${h.Worth:N0}", () => { CloseMenu(); Sell(h); }); }, "What is in the safe comes along. Your cars stay where they are.");

    // ------------------------------------------------------------------ fridge, shower, radio
    public static void Eat(Home h) { if (h.snacks <= 0) { G.hud.Toast("THE FRIDGE IS EMPTY FOR NOW", WARM); return; } if (G.health >= 100) { G.hud.Toast("YOU ARE NOT HUNGRY", WARM); return; } h.snacks--; h.snackT = 0; G.health = Mathf.Min(100, G.health + 20); Sfx.At(Sfx.DoorClose, G.PlayerPos + Vector3.up, .35f, 1.5f, 12); G.hud.Toast("+20 HEALTH", MINT); }
    // blood comes off your skin and people stop staring
    static FieldInfo stain; static void Wash() { if (G.player && G.player.body) { BodyLife.Dry(G.player.body); BodyMarks.Heal(G.player.body); } if (G.player && G.player.body) foreach (var d in G.player.body.GetComponentsInChildren<DecalProjector>()) d.gameObject.SetActive(false); stain ??= typeof(Npcs).GetField("bloody", BindingFlags.NonPublic | BindingFlags.Static); try { stain?.SetValue(null, 0f); } catch (System.Exception x) { Debug.LogException(x); } }
    public static bool Showering { get; private set; } public static int Washed { get; private set; }
    static IEnumerator Shower(Home h)
    {
        scene = true; Showering = true; var pl = G.player; var b = h.body; var rig = G.rig; Vector3 spray = b.P("spray"), stand = b.P("shower"), outw = stand - spray; outw.y = 0; outw.Normalize(); pl.Select(Gun.Fists); pl.Hold(8); var at = new Vector3(spray.x, stand.y + .06f, spray.z) + outw * .12f; float yaw = Mathf.Atan2(outw.x, outw.z) * Mathf.Rad2Deg; pl.Teleport(at, yaw);
        var snd = Sfx.Loop(b.go, Sfx.Hydrant ? Sfx.Hydrant : Sfx.Fountain, 0, 12); snd.pitch = 1.35f; rig.overrideOn = true; rig.ovFov = 55; float left = 0; bool ok = true; for (float t = 0; t < 5f; t += Time.deltaTime)
        {
            if (G.busy) { ok = false; break; } pl.Hold(1); pl.body.Locomote(0); pl.armed.Show(false); snd.volume = Mathf.Min(.35f, t) * Mathf.Clamp01(5 - t); rig.ovPos = stand + outw * 1.15f + Vector3.up * (1.75f - t * .03f); rig.ovLook = at + Vector3.up * 1.2f; left -= Time.deltaTime; if (t > .3f && t < 4.4f && left <= 0) { left = .025f; for (int i = 0; i < 3; i++) Fx.Water(spray + new Vector3(Random.Range(-.07f, .07f), 0, Random.Range(-.07f, .07f)), Vector3.down * 4 + outw * Random.Range(.1f, .5f), .035f); if (Random.value < .12f) Fx.Gas(at + Vector3.up * Random.Range(.4f, 1.4f), Vector3.up * .25f, .5f, 1.6f, .10f); } if (t > 2.2f && t - Time.deltaTime <= 2.2f) Wash(); yield return null;
        }
        Object.Destroy(snd); rig.overrideOn = false; rig.ovFov = 60; Showering = false; if (!G.busy) { pl.Teleport(stand + Vector3.up * .05f, yaw); rig.yaw = yaw; pl.Hold(.3f); } if (ok) { Washed++; G.hud.Toast("CLEAN AGAIN", new Color(.6f, .85f, 1f)); Bus.Emit("home.washed", h); } scene = false;
    }
    static HomeBody radioAt; static AudioSource radio; static int station = -1; public static int Station => station; public static bool RadioPlays => radio && radio.isPlaying;
    public static void Radio(HomeBody b, int st)
    {
        Sfx.Play(Sfx.Click, .6f); if (radioAt != b) { StopRadio(); radioAt = b; } station = st; if (st < 0) { StopRadio(); return; } if (!radio) { var g = new GameObject("radio sound"); g.transform.SetParent(b.t, false); g.transform.position = b.P("sound"); radio = Sfx.Loop(g, Sfx.Murmur ? Sfx.Murmur : Sfx.City, .5f, 16); } radio.Stop(); radio.clip = null; G.hud.Toast(HomeRadio.NAMES[st].ToUpper(), WARM);
    }
    static void StopRadio() { if (radio) Object.Destroy(radio.gameObject); radio = null; radioAt = null; station = -1; }
    static void RadioTick(float dt) { if (station < 0 || !radio) return; if ((radio.transform.position - G.PlayerPos).sqrMagnitude > 70 * 70) { StopRadio(); return; } if (radio.clip) return; var c = HomeRadio.Clip(station); if (!c) return; radio.clip = c; radio.volume = .42f; radio.pitch = 1; radio.loop = true; radio.Play(); }
}
