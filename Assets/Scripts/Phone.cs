using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The phone in your pocket. P takes it out, arrows + Enter + Backspace use it (wheel and number keys work too) while you keep
// walking or driving with WASD. Phone.Tick runs every frame; the pages are in PhoneApps / PhoneSocial, the glass in PhoneUI.
public static class Phone
{
    public static bool IsOpen { get; private set; } public static List<PhotoInfo> Photos => PhoneCam.photos; public static Func<Contact, Transform> Locate;      // where that person really stands, for photos (null: nowhere)
    public static Func<Contact, string, bool> onText;      // somebody else answers this text message (true), otherwise a short default reply comes back
    public static bool silent, charging; public static int ring, wall; public static float battery = 87;
    static readonly List<PhonePage> stack = new List<PhonePage>(); static Gun stow; static float k, usedT, talkT, repT, wheelT, tipT; static Key rep; static AudioSource src, loop; static GameObject rig; static object lastNote;
    static Game G => Game.I; public static bool Ready => rig && PhoneUI.canvas; public static int Ticks { get; private set; } public static PhonePage Page => stack.Count > 0 ? stack[stack.Count - 1] : null; public static int Depth => stack.Count;
    public static bool CanUse { get { var p = G ? G.player : null; return p && G.started && !G.busy && (!G.menu || PhoneType.Busy) && !G.paused && !G.mapOpen && !p.IsDown && !p.Aiming && !p.Swimming && (PhoneCam.On || Gfx.testing || !G.rig.overrideOn); } }      // the last one: no story scene is playing
    // the home screen, in this order: one line an app (its picture is in PhoneArt.Apps, what it opens in Launch)
    public static readonly (string id, string name)[] APPS =
    {
        ("phone", "Phone"),
        ("messages", "Messages"),
        ("camera", "Camera"),
        ("appyard", "Appyard"),
        ("hit", "Contracts"),
        ("gallery", "Gallery"),
        ("yowl", "Yowl"),
        ("map", "Map"),
        ("wallet", "Wallet"),
        ("people", "People"),
        ("store", Store.NAME),
        ("arms", "Silver State"),
        ("tides", "Tides"),
        ("work", "Work"),
        ("settings", "Settings"),
    };

    // ------------------------------------------------------------------ starting up (a new game: Modules.Init, after Bus and Contacts were cleared)
    public static void Init()
    {
        if (IsOpen) Close();
        if (!Ready)
        {
            PhoneUI.Build(); rig = new GameObject("Phone"); src = rig.AddComponent<AudioSource>(); loop = rig.AddComponent<AudioSource>(); foreach (var a in new[] { src, loop }) { a.playOnAwake = false; a.spatialBlend = 0; } loop.loop = true; rig.AddComponent<PhoneEarly>(); rig.AddComponent<PhoneBody>(); rig.AddComponent<PhoneLens>();
            if (!Gfx.testing) { ring = PlayerPrefs.GetInt("vegas.phone.ring", 0); wall = PlayerPrefs.GetInt("vegas.phone.wall", 0); silent = PlayerPrefs.GetInt("vegas.phone.silent", 0) > 0; } else { ring = wall = 0; silent = false; }
            PhoneUI.Wallpaper(wall);
        }
        IsOpen = false; k = 0; stack.Clear(); stow = Gun.Fists; lastNote = null; onText = null; battery = 87; PhoneTexts.Reset(); PhoneWallet.Reset(); PhoneCall.Reset(); PhoneCam.Reset(); Yowl.Reset();
        Bus.on -= OnBus; Bus.on += OnBus; Contacts.changed -= PhoneUI.Dirty; Contacts.changed += PhoneUI.Dirty; Save.writing -= OnWrite; Save.writing += OnWrite; Save.reading -= OnRead; Save.reading += OnRead; Store.Init();
    }
    static void OnBus(string e, object a) { PhoneWallet.OnBus(e, a); Yowl.OnBus(e, a); PhoneCam.OnBus(e, a); Store.OnBus(e, a); if (IsOpen && (e == "message" || e == "post" || e == "friend.new" || e == "enemy.new" || e == "photo")) PhoneUI.Dirty(); }
    static void OnWrite(SaveData d) { d.followers = Feed.followers; } static void OnRead(SaveData d) { Feed.followers = Mathf.Max(12, d.followers); PhoneWallet.Reset(); }
    public static void Set(string key, int v) { if (!Gfx.testing) { PlayerPrefs.SetInt("vegas.phone." + key, v); PlayerPrefs.Save(); } }

    // ------------------------------------------------------------------ sounds
    public static void Beep(AudioClip c, float vol = .6f, float pitch = 1) { if (!src || !c || silent && vol < .5f) return; src.pitch = pitch; src.PlayOneShot(c, vol); }
    public static void Tap() { if (!silent) Sfx.Play(Sfx.Click, .16f, 1.35f); }
    public static void Loop(AudioClip c, float vol) { if (!loop) return; if (!c) { loop.Stop(); loop.clip = null; return; } if (loop.clip == c && loop.isPlaying) return; loop.clip = c; loop.volume = vol; loop.Play(); }

    // ------------------------------------------------------------------ taking it out and putting it away
    public static void Hold() { if (IsOpen) Stow(); }
    static void Stow() { var p = G.player; if (stow == Gun.Fists && !p.InCar && p.gun != Gun.Fists) { stow = p.gun; p.Select(Gun.Fists); } }
    public static bool Open(string app = null, bool ringing = false)
    {
        if (!G || !G.player || !G.hud) return false; if (!Ready) Init(); if (!IsOpen && !CanUse) return false;
        if (!IsOpen)
        {
            IsOpen = true; stack.Clear(); stow = Gun.Fists; if (!ringing) Stow(); PhoneUI.canvas.enabled = true; PhoneUI.body.gameObject.SetActive(true); PhoneUI.Wallpaper(wall); PhoneUI.StatusSoon(); PhoneUI.ClearNotes(); lastNote = Notify.items.Count > 0 ? Notify.items[Notify.items.Count - 1] : null; tipT = usedT < 90 ? 14 : 0; Beep(PhoneArt.Whoosh, .30f); Push(new HomePage(), 0);
        }
        if (app != null) { while (stack.Count > 1) stack.RemoveAt(stack.Count - 1); if (PhoneCam.On) PhoneCam.Exit(); Launch(app); }
        return true;
    }
    public static void Close()
    {
        if (!IsOpen) return; PhoneCall.Abort(); PhoneCam.Exit(); IsOpen = false; Loop(null, 0); Beep(PhoneArt.Whoosh, .22f, .7f); var p = G ? G.player : null; if (p && stow != Gun.Fists && p.gun == Gun.Fists && p.has[(int)stow]) { p.Select(stow); if (p.InCar) p.armed.Show(false); } stow = Gun.Fists; foreach (var s in stack) s.Leave(); stack.Clear(); PhoneUI.Hint(null, 0, 0, 1);
    }
    public static void Push(PhonePage p, int dir = 1) { stack.Add(p); PhoneUI.Show(p, dir); }
    public static void Swap(PhonePage p, int dir = 0) { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); Push(p, dir); }
    public static void Pop() { if (stack.Count <= 1) { Close(); return; } stack.RemoveAt(stack.Count - 1); PhoneUI.Show(Page, -1); Page.fresh = false; }
    public static void Home() { if (!IsOpen) return; while (stack.Count > 1) stack.RemoveAt(stack.Count - 1); PhoneUI.Show(Page, -1); }
    public static void Remove(PhonePage p) { int i = stack.IndexOf(p); if (i < 0) return; if (i == stack.Count - 1) Pop(); else stack.RemoveAt(i); }
    public static void Launch(string app)
    {
        switch (app)
        {
            case "phone": case "contacts": Push(new DialerPage()); break; case "messages": Push(new ThreadsPage()); break; case "camera": PhoneCam.Start(); break; case "gallery": Push(new GalleryPage()); break; case "yowl": case "social": Yowl.Seen(); Push(new YowlPage()); break;
            case "map": Close(); G.SetMap(true); break; case "wallet": Push(new WalletPage()); break; case "work": Push(new WorkPage()); break; case "people": case "relations": Push(new PeoplePage()); break; case "settings": Push(new SettingsPage()); break; case "store": case "shop": Push(new StorePage()); break;
            case "arms": Push(new ArmsPage()); break;
            case "tides": Push(new TidesPage()); break;
            case "neap": Push(new MarketPage()); break;
            case "appyard": Push(new AppyardPage()); break;
            case "hit": Push(new HitPage()); break;
        }
    }
    public static bool Call(string contactId) { var c = Contacts.Get(contactId); if (c == null || PhoneCall.Busy || !Open()) return false; PhoneCall.Start(c); return true; }
    // somebody rings the player: Enter answers (the line and the answers come up as a conversation), Backspace declines
    public static void Incoming(Contact c, string line, List<(string label, Action act)> options, Action missed = null) { if (c != null) PhoneCall.Ring(c, line, options, missed); }
    public static PhotoInfo TakePhoto() { if (!Ready) Init(); return PhoneCam.Shoot(); }

    // ------------------------------------------------------------------ what the player's own controls must leave alone while the phone is out
    public static bool RingOnly => IsOpen && PhoneCall.popped && !PhoneCall.answered;      // it only rings in the pocket: your hands stay free
    public static bool Takes(Key key)
    {
        if (key == Key.E && MarketHost.takes || OddWheel.Takes(key)) return true; if (!IsOpen || RingOnly) return false; if (key == Key.UpArrow || key == Key.DownArrow || key == Key.LeftArrow || key == Key.RightArrow) return true;
        if (key == Key.Digit0 || key >= Key.Digit1 && key <= Key.Digit9) return true; var p = G ? G.player : null; if (key == Key.G && p && !p.InCar) return true; return PhoneCam.On && key == Key.F;
    }
    public static bool TakesMouse { get { if (!IsOpen || RingOnly) return false; return PhoneCam.On || G && G.player && !G.player.InCar; } }
    public static bool TakesWheel => IsOpen && !RingOnly || OddWheel.Open;

    // ------------------------------------------------------------------ input
    static readonly Key[] NAV = { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.PageUp, Key.PageDown };
    static void Input(float dt)
    { if (PhoneType.On) return;
        var kb = Keyboard.current; bool talk = G.hud.Talking; if (talk) talkT = .25f; else if (talkT > 0) talkT -= dt; if (talk || talkT > 0 || G.menu || G.paused || !G.started || OddWheel.Open) return;
        if (kb != null)
        {
            if (!IsOpen) { if (CanUse && (kb.pKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame && !G.player.InCar)) Open(); return; }
            if (RingOnly) { if (PhoneCall.phase != 4) { if (kb.backspaceKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame) Close(); return; } if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Press(Key.Enter); else if (kb.backspaceKey.wasPressedThisFrame) Press(Key.Backspace); else if (kb.pKey.wasPressedThisFrame) Press(Key.P); return; }
            if (kb.pKey.wasPressedThisFrame) { Press(Key.P); if (!IsOpen) return; }
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Press(Key.Enter); if (kb.backspaceKey.wasPressedThisFrame) Press(Key.Backspace); if (!IsOpen) return;
            if (PhoneCam.On) { if (kb.tabKey.wasPressedThisFrame) Press(Key.Tab); if (kb.fKey.wasPressedThisFrame) Press(Key.F); }
            repT -= dt; if (rep != Key.None && (!kb[rep].isPressed)) rep = Key.None; foreach (var n in NAV) if (kb[n].wasPressedThisFrame) { rep = n; repT = .36f; Press(n); } if (rep != Key.None && repT <= 0) { repT = .085f; Press(rep); } if (!IsOpen) return;
            for (int i = 0; i < 10; i++) { var d = i == 0 ? Key.Digit0 : Key.Digit1 + (i - 1); if (kb[d].wasPressedThisFrame || kb[Key.Numpad0 + i].wasPressedThisFrame) { Press(d); break; } } if (!IsOpen) return;
        }
        var m = Mouse.current; if (m == null || !G.MouseFree || !IsOpen) return; wheelT -= dt; float w = m.scroll.ReadValue().y;
        if (PhoneCam.On) { if (Mathf.Abs(w) > .01f) PhoneCam.Zoom(w > 0 ? 1.18f : 1 / 1.18f); if (m.leftButton.wasPressedThisFrame && PhoneCam.Age > .25f) Press(Key.Enter); else if (m.rightButton.wasPressedThisFrame) Press(Key.Backspace); return; }
        if (Mathf.Abs(w) > .01f && wheelT <= 0) { wheelT = .05f; Press(w > 0 ? Key.UpArrow : Key.DownArrow); }
        // a click means trouble: pocket the phone
        if (!G.player.InCar && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) Close();
    }
    public static void Press(Key key)
    {
        if (!IsOpen) { if (key == Key.P || key == Key.UpArrow) Open(); return; } usedT += 1; tipT = Mathf.Min(tipT, 6);
        if (PhoneCall.phase == 4) { if (key == Key.Enter) { PhoneCall.Answer(); return; } if (key == Key.Backspace || key == Key.P) { PhoneCall.Decline(); return; } }
        if (PhoneCam.On) { PhoneCam.Press(key); return; } var pg = Page; if (pg == null) return;
        switch (key)
        {
            case Key.P: if (stack.Count > 1 && !PhoneCall.Busy) { Tap(); Home(); } else Close(); break;
            case Key.Backspace: if (PhoneCall.Busy && pg is CallPage) { PhoneCall.HangUp(); break; } if (!pg.Erase()) { Tap(); Pop(); } break;
            case Key.Enter: Sfx.Play(Sfx.Click, silent ? 0 : .26f, 1.1f); PhoneUI.Activate(); break;
            case Key.UpArrow: PhoneUI.Move(0, -1); break; case Key.DownArrow: PhoneUI.Move(0, 1); break; case Key.LeftArrow: PhoneUI.Move(-1, 0); break; case Key.RightArrow: PhoneUI.Move(1, 0); break;
            case Key.PageUp: if (!pg.Paging(-1)) for (int i = 0; i < 4; i++) PhoneUI.Move(0, -1); break; case Key.PageDown: if (!pg.Paging(1)) for (int i = 0; i < 4; i++) PhoneUI.Move(0, 1); break;
            default: if (key == Key.Digit0) pg.Digit('0'); else if (key >= Key.Digit1 && key <= Key.Digit9) pg.Digit((char)('1' + (key - Key.Digit1))); break;
        }
    }
    public static void Type(string s) { foreach (char c in s) Page?.Digit(c); }

    // ------------------------------------------------------------------ every frame (Game.Update)
    public static int Signal { get { if (!G || !G.player) return 4; if (Aliens.presence > .4f) return (int)Mathf.PingPong(Time.time * 1.3f, 2.4f); return World.InBounds(G.PlayerPos, 0) ? 4 : World.InBounds(G.PlayerPos, 250) ? 2 : 1; } }
    public static void Tick(float dt)
    {
        if (!G || !G.player || !G.hud || !G.started) return; if (!Ready) Init(); Ticks++; float u = Time.unscaledDeltaTime; PhoneWallet.Tick(); PhoneCam.Watch(dt); Yowl.Tick(dt); PhoneCall.Tick(dt); PhoneTexts.Tick(dt); Store.Tick(dt);
        charging = G.player.InCar; battery = Mathf.Clamp(battery + (charging ? dt / 6 : IsOpen ? -dt / 26 : -dt / 120), 7, 100); if (IsOpen && (freshT -= u) <= 0) { freshT = 1; PhoneUI.Dirty(); }
        if (IsOpen && Notify.items.Count > 0) { var n = Notify.items[Notify.items.Count - 1]; if (!ReferenceEquals(n, lastNote)) { lastNote = n; if (!PhoneCam.On && n.title != null && !(Page is ThreadPage tp && tp.Name == n.title)) PhoneUI.Pop(n.title, n.text ?? "", n.color); PhoneUI.Dirty(); } }
        Input(u);
    }
    // runs after everything, also while the game is paused: put it away when it cannot be used, and draw it
    public static void Frame() { if (!G || !G.player || !G.hud || !Ready) return; if (IsOpen && !CanUse) Close(); if (PhoneCam.On && G.hud.Talking) PhoneCam.Exit(); Animate(Time.unscaledDeltaTime); }
    static void Animate(float u)
    {
        bool cam = PhoneCam.On; k = Mathf.MoveTowards(k, IsOpen && !cam ? 1 : 0, u * 3.6f); PhoneCam.Draw(u);
        if (k <= 0 && !IsOpen) { if (PhoneUI.body.gameObject.activeSelf) { PhoneUI.body.gameObject.SetActive(false); PhoneUI.canvas.enabled = false; PhoneUI.Show(null, 0); } return; }
        if (IsOpen && !cam) PhoneUI.Tick(u); if (PhoneUI.body.gameObject.activeSelf != (k > 0)) PhoneUI.body.gameObject.SetActive(k > 0);
        // beside the speedometer while driving; out of the way of subtitles and conversations
        var p = G.player; bool mid = p.InCar && !G.hud.Talking && !G.hud.Speaking; float e = 1 - Mathf.Pow(1 - k, 3), sc = Screen.height < 860 ? 1.14f : 1; xNow = Mathf.Lerp(xNow, mid ? -600 : -214, 1 - Mathf.Exp(-u * 8)); float x = xNow * (sc > 1 ? 1.02f : 1); bool shake = PhoneCall.phase == 4 && Mathf.Repeat(Time.unscaledTime, 1.1f) < .5f;
        var b = PhoneUI.body; b.anchoredPosition = new Vector2(x + (shake ? Mathf.Sin(Time.unscaledTime * 70) * 1.6f : 0), Mathf.Lerp(-PhoneUI.H * sc - 90, 50, e)); b.localRotation = Quaternion.Euler(0, 0, (1 - e) * -9 + (shake ? Mathf.Sin(Time.unscaledTime * 63) * .5f : 0)); b.localScale = Vector3.one * (sc * Mathf.Lerp(.94f, 1, e));
        if (tipT > 0) tipT -= u; PhoneUI.Hint(IsOpen && !cam && k > .9f && tipT > 0 ? (PhoneCall.phase == 4 ? "Enter  answer     Backspace  decline" : "Arrows + Enter     Backspace  back     P  put away") : null, x, 14, sc);
    }
    static float xNow = -214, freshT;
}

// Balance changes, with a best guess at what they were for.
public static class PhoneWallet
{
    public class Tx { public string label; public int amount; public float hour; public bool own; } public const int KEEP = 40; public static readonly List<Tx> list = new List<Tx>(); static int last; static bool known; static float at, hintT; static string hint; static Game G => Game.I;
    public static void Reset() { known = false; list.Clear(); hint = null; at = hintT = -9; }
    public static string Nice(string s) { if (string.IsNullOrEmpty(s)) return s; var c = s.ToLowerInvariant().ToCharArray(); bool up = true; for (int i = 0; i < c.Length; i++) { if (up && char.IsLetter(c[i])) { c[i] = char.ToUpperInvariant(c[i]); up = false; } else if (c[i] == ' ' || c[i] == '-') up = true; } return new string(c); }
    public static void OnBus(string e, object a)
    {
        string h = e == "robbed" || e == "robbed.clean" ? "Robbery: " + Nice((a as RobInfo)?.place ?? "somewhere") : e == "store.bought" ? a as string : e == "taxi.done" ? "Taxi ride" : e == "date.done" ? "Night out" : e == "mission.done" ? "Job: " + (a as string) : e == "service.arrived" && !(a as string ?? "").StartsWith("easygone") ? "Service: " + (a as string) : null; if (string.IsNullOrEmpty(h)) return;
        if (Time.time - at < .4f && list.Count > 0) { if (!list[0].own) list[0].label = h; } else { hint = h; hintT = Time.time; }
    }
    // somebody knows exactly what the money was for: a line of its own
    public static void Note(string label, int d)
    {
        int before = G.money - d; if (known && before != last) Enter(Guess(before - last), before - last, false); known = true; last = G.money; Enter(label, d, true);
    }
    static void Enter(string l, int d, bool own)
    {
        if (!own && list.Count > 0 && !list[0].own && list[0].label == l && Time.time - at < 1.5f && Math.Sign(list[0].amount) == Math.Sign(d)) list[0].amount += d; else list.Insert(0, new Tx { label = l, amount = d, hour = G.timeOfDay, own = own }); if (list.Count > KEEP) list.RemoveAt(list.Count - 1); at = Time.time; if (Phone.IsOpen) PhoneUI.Dirty();
    }
    static string Guess(int d)
    {
        if (hint != null && Time.time - hintT < .6f) { var h = hint; hint = null; return h; } if (Shops.open != null) return Nice(Shops.open.name);
        if (d < 0) return !G.busy ? "Payment" : G.health <= 0 ? "Hospital bill" : Aliens.presence > .3f ? "Pockets emptied" : "Police fine"; return d >= 200000 ? "Mothership bounty" : Aliens.presence > .2f && (d == 400 || d == 5000) ? "Alien bounty" : d >= 200 && d <= 1000 && d % 100 == 0 ? "Found cash" : "Income";
    }
    public static void Tick()
    {
        if (!known) { known = true; last = G.money; return; } int d = G.money - last; if (d == 0) return; last = G.money; Enter(Guess(d), d, false);
    }
}

// One call at a time: ringing out, talking, over, or somebody ringing you.
public static class PhoneCall
{
    public class Recent { public string name, number, id; public Color color; public int kind; public float hour; }      // kind: 0 out, 1 in, 2 missed, 3 no answer
    public static readonly List<Recent> recents = new List<Recent>(); public static int missed; public static Contact c; public static string name, number, state, caption; public static Color color; public static int phase; public static bool popped, answered; public static List<(string label, Action act)> opts = new List<(string, Action)>();
    class Wait { public Contact c; public string line; public List<(string, Action)> o; public Action missed; public float left; } static readonly List<Wait> queue = new List<Wait>(); static Wait ringing; static float t, ringT, idle, quiet; static int rings, second; static CallPage page; static Action answer; static bool incoming; static Recent log;
    static Game G => Game.I; public static bool Busy => phase != 0; public static bool Live => phase == 2; public static float Seconds => t;
    public static void Reset() { phase = 0; queue.Clear(); ringing = null; recents.Clear(); missed = 0; page = null; nums.Clear(); opts.Clear(); popped = false; }

    // ------------------------------------------------------------------ numbers
    static readonly Dictionary<string, string> nums = new Dictionary<string, string>();
    public static string Number(Contact c)
    {
        if (c.id == "police" || c.id == "ambulance" || c.id == "fire") return "911"; if (nums.TryGetValue(c.id, out var n)) return n; uint h = 17; foreach (char ch in c.id) h = h * 31 + ch;
        for (int i = 0; i < 100; i++) { n = "702-555-0" + (100 + (h + (uint)i) % 100); if (!nums.ContainsValue(n)) break; } nums[c.id] = n; return n;
    }
    static string Digits(string s) { var b = new System.Text.StringBuilder(); foreach (char ch in s) if (char.IsDigit(ch)) b.Append(ch); return b.ToString(); }
    public static string Pretty(string d) => d.Length == 10 ? $"{d.Substring(0, 3)}-{d.Substring(3, 3)}-{d.Substring(6)}" : d.Length == 7 ? $"{d.Substring(0, 3)}-{d.Substring(3)}" : d;
    static readonly Dictionary<string, (string who, string[] lines)> EGGS = new Dictionary<string, (string, string[])>
    {
        { "0", ("Operator", new[] { "Operator. How may I disappoint you today?", "Operator. Every line is busy except this one, sadly." }) }, { "411", ("Directory", new[] { "Directory enquiries. City and listing, please... no, sir, I cannot look up your dignity." }) },
        { "311", ("City Services", new[] { "To report a pothole, press one. To report a crater, please describe the spaceship." }) }, { "777", ("Lucky Line", new[] { "Ding ding ding! You are caller number seven. Your prize is seven dollars. Spend it wisely." }) },
        { "666", ("The Basement", new[] { "You have reached the tax office. Your wait time is: yes." }) }, { "5551212", ("Time and Heat", new[] { "It is hot. At the tone, it will still be hot." }) }, { "51", ("Unlisted", new[] { "You did not dial this number. We did not answer. Have a normal day." }) },
        { "5151", ("Unlisted", new[] { "Please stop. You are lighting up the whole board in here." }) }, { "123", ("Talking Clock", new[] { "Testing, testing. Who keeps calling this? It's a clock, buddy." }) }, { "1234567", ("Somebody tired", new[] { "You are the ninth person today. Nine. Please learn a second number." }) },
        { "999", ("Wrong Continent", new[] { "You have reached emergency services on a different continent. Try 911, love." }) }, { "112", ("Wrong Continent", new[] { "This number works in a lot of lovely places. You are not in one of them. Try 911." }) }, { "21", ("Blackjack Hotline", new[] { "Dealer shows six. Hit or stand?... Too slow. You busted." }) },
        { "88", ("Chapel of Quick Decisions", new[] { "Thirty minute weddings, five minute refunds. Do you take this phone call?" }) }, { "1111", ("Wish Line", new[] { "Your wish has been received and placed under the other wishes." }) }, { "2468", ("Cheer Squad", new[] { "Who do we appreciate? Not prank callers! Goooo away!" }) },
        { "37", ("Roulette Support", new[] { "Red. No, black. Hang on. Green. It was green. I'm so sorry." }) }, { "00", ("Double Zero", new[] { "House wins. Thank you for calling." }) }, { "7025550100", ("Fortune Booth", new[] { "I see... a long drive, a short fuse, and a man named Kyle.", "The spirits say: not that slot machine. The one next to it.", "Your lucky number is whatever you did not bet on." }) },
        { "1800", ("Hold Music", new[] { "Your call is important to us. Please enjoy eleven minutes of pan flute." }) }, { "7777777", ("Lucky Line, Gold", new[] { "Seven sevens! You win our admiration. It is not redeemable." }) },
    };
    static readonly string[] STRANGERS = { "Wrong number. But you have a nice breathing pattern.", "Is this about the parrot? Please say it's about the parrot.", "Dave's Discount Dentistry, we'll see you when we see you.", "Mom? No? Okay. Hi anyway.", "I told you never to call me at the buffet.", "This is a bail bond office. Give it a week.", "You've reached the pool. The pool is closed. Sharks again.", "Who is this? Never mind. I've decided not to care.", "Hello? ...Hello? ...It's the silent guy again, honey.", "Sorry, the number you want is three digits luckier.", "Magician's residence. You'll get a person in a second. Ta-da.", "We're out of shrimp. Stop calling about the shrimp.", "Laundromat. Your pants won. I mean, they're done.", "If you are selling something, I already lost everything at craps." };
    static bool seven;

    // ------------------------------------------------------------------ calling somebody
    public static void Start(Contact who) { if (Busy) return; c = who; name = who.name; number = Number(who); color = who.color; answer = null; Begin(); }
    public static void Dial(string d)
    {
        d = Digits(d); if (d.Length == 0 || Busy) return; if (d == "911" || d == "1911") { Emergency(); return; }
        foreach (var x in Contacts.all) if (!x.hidden) { var n = Digits(Number(x)); if (n != "911" && (n == d || d.Length == 7 && n.EndsWith(d) || d.Length == 11 && d.EndsWith(n))) { Start(x); return; } }
        c = null; number = Pretty(d); color = PhoneUI.Hex("51607a"); string who = null, line = null; if (EGGS.TryGetValue(d, out var egg)) { who = egg.who; line = egg.lines[UnityEngine.Random.Range(0, egg.lines.Length)]; } else if (d.Length >= 7) { uint h = 7; foreach (char ch in d) h = h * 33 + ch; line = STRANGERS[h % (uint)STRANGERS.Length]; who = "Unknown"; }
        name = who ?? number; var said = line; answer = said == null ? (Action)null : () => { caption = said; G.hud.Say(name, said); if (number == "777" && !seven) { seven = true; G.money += 7; Sfx.Play(Sfx.Jackpot, .5f); } }; Begin(); if (said == null) rings = 1;
    }
    // 911 asks first which service you need
    static void Emergency()
    {
        c = null; name = "Emergency"; number = "911"; color = PhoneUI.Hex("d7263d"); answer = () =>
        {
            caption = "911, what is your emergency?"; opts.Clear(); void Add(string label, string id) => opts.Add((label, () => { var x = Contacts.Get(id); if (x == null || x.dead || x.onCall == null) { caption = "All units are busy right now. Stay where you are."; opts.Clear(); idle = -2; return; } c = x; name = x.name; color = x.color; caption = "Connecting you now..."; opts.Clear(); log.name = x.name; log.id = x.id; log.color = x.color; Bus.Emit("call", x); Safe(() => x.onCall(x)); Refresh(); }));
            Add("Police", "police"); Add("Ambulance", "ambulance"); Add("Fire department", "fire"); opts.Add(("Nothing, sorry", () => { caption = "This line is for emergencies."; opts.Clear(); }));
        }; Begin(); rings = 1;
    }
    static void Begin()
    {
        phase = 1; incoming = false; t = 0; ringT = .25f; idle = 0; caption = null; state = "Calling..."; opts.Clear(); rings = UnityEngine.Random.Range(2, 4); log = new Recent { name = name, number = number, id = c?.id, color = color, hour = G.timeOfDay }; Log(log); page = new CallPage(); Phone.Push(page);
    }
    static void Log(Recent r) { recents.Insert(0, r); if (recents.Count > 20) recents.RemoveAt(recents.Count - 1); }
    static void Safe(Action a) { try { a?.Invoke(); } catch (Exception x) { Debug.LogException(x); } }
    static void Refresh() { List<(string label, Action act)> o = null; if (c != null && c.options != null) try { o = c.options(c); } catch (Exception x) { Debug.LogException(x); } if (c != null) { opts.Clear(); if (o != null) opts.AddRange(o); } PhoneUI.Dirty(); }
    static void Connect()
    {
        if (c != null && (c.dead || c.onCall == null) || c == null && answer == null) { log.kind = 3; Over(c != null && c.dead || c == null ? "Number not in service" : "No answer"); return; }
        phase = 2; t = idle = quiet = 0; second = 0; state = "0:00"; Phone.Beep(PhoneArt.Pop, .25f, .8f); if (c == null) Safe(answer); else { var who = c; Bus.Emit("call", who); Safe(() => who.onCall(who)); if (phase == 2 && c == who) Refresh(); } PhoneUI.Dirty();
    }
    public static void Choose(int i)
    {
        if (phase != 2 || i < 0 || i >= opts.Count) return; idle = 0; var a = opts[i].act; int n = opts.Count; var who = c; Safe(a); if (phase == 2 && c == who && c != null) Refresh(); PhoneUI.Dirty();
    }
    static void Over(string why) { phase = 3; state = why; t = 0; opts.Clear(); Phone.Loop(null, 0); Phone.Beep(PhoneArt.Ended, .5f); PhoneUI.Dirty(); }
    // the phone is put away: whatever was going on is over at once
    public static void Abort() { if (phase == 0) return; int was = phase; Phone.Loop(null, 0); var w = ringing; ringing = null; phase = 0; popped = false; page = null; c = null; opts.Clear(); if (was == 4) { missed++; if (w != null) Safe(w.missed); } }
    public static void HangUp() { if (phase == 3 || phase == 0) { Finish(); return; } if (phase == 4) { Decline(); return; } Over("Call ended"); }
    static void Finish() { Phone.Loop(null, 0); bool away = popped; phase = 0; popped = false; var p = page; page = null; c = null; if (!Phone.IsOpen) return; if (away) Phone.Close(); else if (p != null) Phone.Remove(p); }

    // ------------------------------------------------------------------ being called
    public static void Ring(Contact who, string line, List<(string label, Action act)> o, Action missedCall) { if (queue.Count < 4) queue.Add(new Wait { c = who, line = line, o = o, missed = missedCall, left = 90 }); }
    static void Pick()
    {
        var w = queue[0]; if (!Phone.CanUse || G.hud.Talking || G.hud.Speaking || Phone.IsOpen && PhoneCam.On) return; queue.RemoveAt(0); bool was = Phone.IsOpen; if (!Phone.Open(null, true)) return; popped = !was; answered = false; ringing = w; phase = 4; t = 0; c = w.c; name = w.c.name; number = Number(w.c); color = w.c.color; state = "Incoming call"; caption = null; opts.Clear(); incoming = true;
        log = new Recent { name = name, number = number, id = c.id, color = color, kind = 2, hour = G.timeOfDay }; Log(log); page = new CallPage(); Phone.Push(page, 0); if (Phone.silent) Phone.Loop(PhoneArt.Buzz, .35f); else Phone.Loop(PhoneArt.Ringtone(Phone.ring), .55f);
    }
    public static void Answer()
    {
        if (phase != 4) return; answered = true; Phone.Loop(null, 0); Phone.Hold(); log.kind = 1; phase = 2; t = idle = quiet = 0; second = 0; state = "0:00"; var w = ringing; ringing = null; Phone.Beep(PhoneArt.Pop, .3f, .8f); G.hud.Talk(w.c.name, w.line, w.o == null ? null : new List<(string label, Action act)>(w.o)); PhoneUI.Dirty();
    }
    public static void Decline() { if (phase != 4) return; Miss("Declined"); }
    static void Miss(string why) { var w = ringing; ringing = null; missed++; Over(why); if (w != null && why == "Missed call") Notify.Push(why, w.c.name, w.c.color); if (w != null) Safe(w.missed); }

    public static void Tick(float dt)
    {
        for (int i = queue.Count - 1; i >= 0; i--) { queue[i].left -= dt; if (queue[i].left <= 0) { var w = queue[i]; queue.RemoveAt(i); missed++; Log(new Recent { name = w.c.name, number = Number(w.c), id = w.c.id, color = w.c.color, kind = 2, hour = G.timeOfDay }); Notify.Push("Missed call", w.c.name, w.c.color); Safe(w.missed); } }
        if (phase == 0) { if (queue.Count > 0) Pick(); return; } t += dt;
        switch (phase)
        {
            case 1:
                ringT -= dt; if (ringT <= 0) { if (rings-- <= 0) { Phone.Loop(null, 0); Connect(); break; } ringT = 1.9f; Phone.Beep(PhoneArt.RingBack, .55f); } break;
            case 2:
                bool busy = G.hud.Talking || G.hud.Speaking; quiet = busy ? 0 : quiet + dt; if (busy) idle = 0; else idle += dt; int sec = (int)t; if (sec != second) { second = sec; state = $"{sec / 60}:{sec % 60:00}"; PhoneUI.Dirty(); }
                if (incoming) { if (!G.hud.Talking && t > .6f && quiet > .4f) Over("Call ended"); } else if (opts.Count == 0 ? quiet > (caption != null ? 4.2f : 2.4f) && idle > 2.4f : idle > 25) Over("Call ended"); break;
            case 3: if (t > 1.5f) Finish(); break;
            case 4: if (t > 12) Miss("Missed call"); break;
        }
    }
}
