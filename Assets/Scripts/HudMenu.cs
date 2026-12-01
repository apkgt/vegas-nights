using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Main menu (story, free roam, options, controls, quit) and the pause menu, which share the options page.
public partial class Hud
{
    class Row { public string label; public Func<string> value; public Action enter; public Action<int> change; public string note; }
    GameObject menuRoot, pauseRoot; Text menuHead, menuNote, pauseHead; readonly List<Text> mRows = new List<Text>(); readonly List<Image> mBack = new List<Image>(); List<Row> rows = new List<Row>(); int mSel; string page = ""; bool pauseMode; Image menuShade; Vector2 lastMouse; Text ctlText;
    public int EscFrame; public bool MenuOpen => menuRoot && menuRoot.activeSelf; public string MenuPage => page; public int MenuCount => rows.Count;

    void BuildMenu()
    {
        menuShade = Img(transform, null, new Color(.02f, .01f, .05f, .45f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(5000, 5000)); menuRoot = menuShade.gameObject; menuRoot.name = "menu";
        var side = Img(menuRoot.transform, null, new Color(0, 0, 0, .45f), new Vector2(.5f, .5f), new Vector2(-620, 0), new Vector2(760, 2400)); var t1 = T(menuRoot.transform, "VEGAS", fd, 150, TextAnchor.MiddleLeft, GOLD, new Vector2(.5f, .5f), new Vector2(-360, 380), new Vector2(1000, 170)); var o1 = t1.gameObject.AddComponent<Outline>(); o1.effectColor = new Color(1, .3f, .55f, .55f); o1.effectDistance = new Vector2(4, -4); T(menuRoot.transform, "N I G H T S", fd, 58, TextAnchor.MiddleLeft, PINK, new Vector2(.5f, .5f), new Vector2(-356, 276), new Vector2(1000, 70));
        menuHead = T(menuRoot.transform, "", fd, 40, TextAnchor.MiddleLeft, new Color(1, 1, 1, .9f), new Vector2(.5f, .5f), new Vector2(-356, 196), new Vector2(1000, 60));
        for (int i = 0; i < 10; i++) { var b = Img(menuRoot.transform, round, new Color(1, 1, 1, .0f), new Vector2(.5f, .5f), new Vector2(-560, 120 - i * 56), new Vector2(640, 50), Image.Type.Sliced); mBack.Add(b); mRows.Add(T(b.transform, "", fd, 34, TextAnchor.MiddleLeft, Color.white, new Vector2(0, .5f), new Vector2(26, 0), new Vector2(590, 48))); }
        menuNote = T(menuRoot.transform, "", fb, 22, TextAnchor.UpperLeft, new Color(1, 1, 1, .75f), new Vector2(.5f, .5f), new Vector2(-520, -478), new Vector2(680, 70)); menuNote.horizontalOverflow = HorizontalWrapMode.Wrap;
        ctlText = T(menuRoot.transform, "", fb, 24, TextAnchor.UpperLeft, new Color(1, 1, 1, .92f), new Vector2(.5f, .5f), new Vector2(330, 120), new Vector2(980, 700)); ctlText.lineSpacing = 1.28f; ctlText.horizontalOverflow = HorizontalWrapMode.Wrap;
        T(menuRoot.transform, "Real Las Vegas street & building data © OpenStreetMap contributors (ODbL)", fb, 16, TextAnchor.MiddleRight, new Color(1, 1, 1, .5f), new Vector2(1, 0), new Vector2(-30, 26), new Vector2(900, 26)); menuRoot.SetActive(false);
    }
    const string CREDITS = "<b>Map</b>  \u00a9 OpenStreetMap contributors, Open Database Licence (openstreetmap.org/copyright)\n<b>Movement</b>  data from mocap.cs.cmu.edu, created with funding from NSF EIA-0196217\n<b>Sounds</b>  USC School of Cinematic Arts and Sunset Editorial libraries, Free Firearm Library (archive.org), CC0; siren from Wikimedia Commons, public domain\n<b>Photo textures</b>  Poly Haven, CC0          <b>Body base meshes</b>  Blender Human Base Meshes, CC0\n<b>Voices</b>  made with Kokoro-82M by hexgrad, Apache License 2.0\n<b>Advert music</b>  Midnight Drive by congusbongus, CC0\n<b>Made with</b>  Unity and Blender\n\nThe people, businesses and products in this game are made up. Real street names come from the map.\nNot connected with or approved by any company or place.";
    const string CONTROLS = "<b>WASD</b>  walk / drive          <b>Mouse</b>  look          <b>Shift</b>  sprint / roadster thrusters\n<b>Space</b>  jump / handbrake          <b>Ctrl</b>  crouch          <b>Q</b>  roadster: lift off\n<b>Right mouse</b>  aim          <b>Left mouse</b>  fire, punch          <b>R</b>  reload / flip car\n<b>1 - 8</b>, wheel  weapons          <b>G</b>  grenade\n<b>F</b>  get in / out, carjack          <b>E</b>  shops, use, ride a cab          <b>Y</b>  talk to people\n<b>Pulled over</b>  stop, then <b>E</b> pay or <b>X</b> argue          <b>Aim at a clerk</b>  rob the place (<b>E</b> shout, hurry, grab)\n<b>P</b>  phone (arrows, Enter, Backspace)          <b>M</b>  map          <b>H</b>  horn / hold a person as a shield          <b>C</b>  camera distance\n<b>T</b>  hold to speed up time          <b>Tab</b>  hide the help line          <b>Esc</b>  pause\n<b>Online:</b>  <b>Enter</b>  chat          <b>Tab</b>  players (hold)          <b>Y</b>  give, crew, places          <b>B</b>  emotes          <b>J</b>  join a crew";

    public void OpenMenu(bool pause) { pauseMode = pause; menuRoot.SetActive(true); menuRoot.transform.SetAsLastSibling(); menuShade.color = pause ? new Color(0, 0, 0, .62f) : new Color(.02f, .01f, .05f, .30f); Page("main"); }
    public void CloseMenu() { menuRoot.SetActive(false); page = ""; }
    static string OnOff(bool b) => b ? "ON" : "OFF"; static readonly string[] GORE = { "OFF", "BLOOD", "FULL" };
    void Page(string p)
    {
        page = p; rows = new List<Row>(); mSel = 0; ctlText.text = ""; var G = Game.I; menuHead.text = p == "main" ? (pauseMode ? "PAUSED" : "") : p == "options" ? "OPTIONS" : p == "controls" ? "CONTROLS" : p == "credits" ? "CREDITS" : p == "cheats" ? "TRY A WANTED LEVEL" : "";
        Row R(string l, Action a, string note = null) { var r = new Row { label = l, enter = a, note = note }; rows.Add(r); return r; } Row V(string l, Func<string> v, Action<int> c, string note = null) { var r = new Row { label = l, value = v, change = c, note = note }; r.enter = () => c(1); rows.Add(r); return r; }
        if (p == "main" && !pauseMode)
        {
            if (Save.Exists(GameMode.Story)) R("CONTINUE STORY", () => G.StartGame(GameMode.Story, false), Story.SaveLine()); R("NEW STORY", () => G.StartGame(GameMode.Story, true), "Arrive with a bag, a phone and one friend in the city. Twelve missions."); R("FREE ROAM", () => G.StartGame(GameMode.Free, false), "The whole city, no missions. Your money, cars and friends are kept."); R("ONLINE", () => Page("online"), Online.NOTE); R("OPTIONS", () => Page("options")); R("CONTROLS", () => Page("controls")); R("CREDITS", () => Page("credits")); R("QUIT", () => Application.Quit()); if (Gfx.testing) mSel = rows.FindIndex(x => x.label == "FREE ROAM");
        }
        else if (p == "main")
        {
            R("RESUME", () => G.SetPaused(false)); if (Save.mode == GameMode.Story && Story.Running) R("RESTART MISSION", () => { G.SetPaused(false); Story.Retry(); }); if (Save.mode == GameMode.Story && Story.Running) R("LEAVE MISSION", () => { G.SetPaused(false); Story.Abort("You left the mission"); }); if (Online.On) R("PLAYERS", () => Page("online.players"), "Who is here. Crews, presents, and (for the host) the door."); if (Online.Hosting) R("EVENTS AND RULES", () => Page("online.events"), "Races, the visitors, and whether players can hurt each other."); R("MAP", () => { G.SetPaused(false); G.SetMap(true); }); R("OPTIONS", () => Page("options")); R("CONTROLS", () => Page("controls")); R("TRY A WANTED LEVEL", () => Page("cheats")); R(Online.On ? "LEAVE THE GAME" : "SAVE AND LEAVE TO MENU", () => G.ToMenu()); R("QUIT GAME", () => { Save.Write(); Application.Quit(); });
        }
        else if (p == "options")
        {
            V("GRAPHICS", () => Gfx.NAMES[Gfx.Q], d => Gfx.Set((GfxLevel)((Gfx.Q + d + 4) % 4)), null).note = "g"; V("RAY TRACING", () => OnOff(Options.RayTracing), d => { Options.RayTracing = !Options.RayTracing; CityRays.Apply(); }, "Reflections, shadows and shade traced through the whole city. Heavy: needs a strong graphics chip.");
            V("GORE", () => GORE[Options.Gore], d => Options.Gore = (Options.Gore + d + 3) % 3, "Full: limbs come off, heads burst, bloody footprints. Off: no blood at all."); V("CRIME", () => Crime.NAMES[Crime.Level], d => Crime.Level += d, "What others get up to: car thieves, robbers, gangs. Wild: all the time."); V("VOICES", () => OnOff(Options.Voices), d => Options.Voices = !Options.Voices, "People speak their lines out loud. Some of them swear."); V("VOLUME", () => Mathf.RoundToInt(AudioListener.volume * 100) + " %", d => Options.Volume = Mathf.Clamp01(AudioListener.volume + d * .1f)); V("MOUSE SPEED", () => Mathf.RoundToInt(Options.Mouse * 100) + " %", d => Options.Mouse = Mathf.Clamp(Options.Mouse + d * .1f, .2f, 3f)); V("FULL SCREEN", () => OnOff(Screen.fullScreen), d => { if (!Screen.fullScreen) { var r = Screen.currentResolution; Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow); } else Screen.SetResolution(1600, 900, FullScreenMode.Windowed); }); R("BACK", () => Page("main"));
        }
        else if (p == "cheats") { for (int i = 0; i <= 6; i++) { int n = i; R(n == 0 ? "NONE" : new string('★', n), () => { G.SetPaused(false); G.SetStars(n); if (n == 0) G.ClearWanted(); }, n == 6 ? "They come." : null); } R("BACK", () => Page("main")); }
        else if (p == "controls") { R("BACK", () => Page("main")); ctlText.text = CONTROLS; }
        else if (p == "credits") { R("BACK", () => Page("main")); ctlText.text = CREDITS; }
        else if (p.StartsWith("online")) OnlinePage(p);
        DrawMenu();
    }
    void DrawMenu()
    {
        for (int i = 0; i < mRows.Count; i++) { bool on = i < rows.Count; mBack[i].gameObject.SetActive(on); if (!on) continue; var r = rows[i]; bool sel = i == mSel; mRows[i].text = r.label + (r.value != null ? "     <color=#ffd27a>‹ " + r.value() + " ›</color>" : ""); mRows[i].supportRichText = true; mRows[i].color = sel ? Color.white : new Color(1, 1, 1, .62f); mBack[i].color = sel ? new Color(1, .25f, .56f, .55f) : new Color(1, 1, 1, 0); }
        menuNote.text = mSel < rows.Count ? rows[mSel].note == "g" ? Gfx.DESC[Gfx.Q] : rows[mSel].note ?? "" : "";
    }
    public void MenuPick(int i) { if (i < 0 || i >= rows.Count) return; mSel = i; Sfx.Play(Sfx.Click, .6f); rows[i].enter?.Invoke(); if (MenuOpen) DrawMenu(); }
    public void MenuPick(string label) => MenuPick(rows.FindIndex(r => r.label == label));
    public void MenuTick()
    {
        if (!MenuOpen || OnlineMenuTick()) return; var k = Keyboard.current; var m = Mouse.current; bool mouse = m != null && !Gfx.testing;
        if (k != null)
        {
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) { mSel = (mSel + 1) % rows.Count; Sfx.Play(Sfx.Click, .4f); DrawMenu(); } if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) { mSel = (mSel - 1 + rows.Count) % rows.Count; Sfx.Play(Sfx.Click, .4f); DrawMenu(); }
            int d = (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame ? 1 : 0) - (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame ? 1 : 0); if (d != 0 && rows[mSel].change != null) { rows[mSel].change(d); Sfx.Play(Sfx.Click, .5f); DrawMenu(); }
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) { MenuPick(mSel); return; } if (k.escapeKey.wasPressedThisFrame && page != "main") { EscFrame = Time.frameCount; Page("main"); return; }
        }
        if (!mouse) return; var mp = m.position.ReadValue(); int over = -1; for (int i = 0; i < rows.Count && i < mBack.Count; i++) if (RectTransformUtility.RectangleContainsScreenPoint(mBack[i].rectTransform, mp, null)) over = i; if (over >= 0 && (mp - lastMouse).sqrMagnitude > 1 && over != mSel) { mSel = over; DrawMenu(); } lastMouse = mp; if (m.leftButton.wasPressedThisFrame && over >= 0) MenuPick(over);
    }
}
