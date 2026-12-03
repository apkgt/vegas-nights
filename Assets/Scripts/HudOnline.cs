using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Everything online mode puts on the screen: the menu pages (host, join, address, name, players, events), name tags over the other
// players' heads, blips and pins on both maps, chat at the bottom left, the list of players while Tab is held, and the race panel.
public partial class Hud
{
    // ------------------------------------------------------------------ menu pages
    readonly NetText onEdit = new NetText(); string onEditRow; Action<string> onEditSet; NetFinder onFinder; int onFound = -1, onWho = -1, onSeenPlayers = -1, onSeenPhase = -1; string onMsg = "", onPass = "", onAddr; public bool OnlineEditing => onEditRow != null; public int OnlineGames => onFinder != null ? onFinder.games.Count : 0; public static int OnlineFindPort = Wire.FIND, OnlineHostPort = Wire.PORT;
    const string ON_ABOUT = "Walk, drive, fight and race through the same city with up to seven others. Everybody keeps their own money, guns, homes and cars here, apart from the other modes.\n\n<b>Same network</b>\nOne of you hosts a game, the others find it under JOIN A GAME.\n\n<b>Over the internet</b>\nThe host forwards UDP port 7777 to this computer in the router and gives out the public address. The others use JOIN BY ADDRESS.\n\nThe computer may ask whether Vegas Nights may use the local network: allow it.\nTraffic, people in the street and the police are everybody's own.";
    static bool OnAddrChar(char c) => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == ':';
    void OnlinePage(string p)
    {
        var G = Game.I; void R(string l, Action a, string note = null) => rows.Add(new Row { label = l, enter = a, note = note }); void V(string l, Func<string> v, Action<int> c, string note = null) { var r = new Row { label = l, value = v, change = c, note = note }; r.enter = () => c(1); rows.Add(r); }
        // a line to type into: Enter begins, Enter ends
        void E(string l, Func<string> get, Action<string> set, int max, Func<char, bool> ok, bool hide, string note) { var r = new Row { label = l, note = note }; r.value = () => { string s = onEditRow == l ? onEdit.text : get() ?? ""; if (hide) s = new string('*', s.Length); return onEditRow == l ? s + (Mathf.Repeat(Time.unscaledTime * 2, 1) < .5f ? "_" : " ") : s.Length > 0 ? s : "none"; }; r.enter = () => { onEditRow = l; onEditSet = set; onEdit.max = max; onEdit.allow = ok; onEdit.Begin(get()); }; rows.Add(r); }
        if (onEditRow != null) { onEditRow = null; onEditSet = null; onEdit.End(); } if (p != "online.join" && onFinder != null) { onFinder.Dispose(); onFinder = null; }
        if (onAddr == null) onAddr = Gfx.testing ? "" : PlayerPrefs.GetString("vegas.net.last", "");
        switch (p)
        {
            case "online":
                menuHead.text = "ONLINE"; R("HOST A GAME", () => Page("online.host"), "Others join this computer."); R("JOIN A GAME", () => Page("online.join"), "Games on this network."); R("JOIN BY ADDRESS", () => Page("online.address"), "A game on another network."); E("YOUR NAME", () => Online.MyName, s => Online.MyName = s, Wire.NAME, null, false, "What the others see above your head."); R("BACK", () => Page("main")); ctlText.text = ON_ABOUT; break;
            case "online.host":
                menuHead.text = "HOST A GAME"; NetHome.Refresh(); E("GAME NAME", () => Online.GameName, s => Online.GameName = s, 24, null, false, "What the others see in their list."); V("PVP", () => OnOff(Online.WantPvp), d => Online.WantPvp = !Online.WantPvp, "On: players can hurt each other (crews never can). Off: nobody can."); E("PASSWORD", () => Online.HostPassword, s => Online.HostPassword = s, 24, null, true, "Empty: everybody on the network may join. It is never sent as plain text."); R("START", () => { if (!Online.Host(OnlineHostPort, OnlineFindPort)) OnlineMessage(Online.Status); }, "Other players can come and go at any time."); R("BACK", () => Page("online"));
                ctlText.text = "<b>The address of this computer</b>\n" + OnAddresses() + "\n\nPlayers on the same network see the game in their list, or type this address.\n\nPlayers elsewhere need your public address (search the web for \"what is my IP\"), and your router must pass UDP port " + OnlineHostPort + " on to this computer.\n\nIf you leave, the game ends for everybody."; break;
            case "online.join":
                menuHead.text = "JOIN A GAME"; if (onFinder == null) onFinder = new NetFinder(OnlineFindPort, OnlineHostPort); onFound = onFinder.version; for (int i = 0; i < onFinder.games.Count && i < 7; i++) { var g = onFinder.games[i]; bool ok = g.version == Wire.VERSION; R($"{g.name}   <size=24>{g.players}/{g.max}{(g.pvp ? "   PvP" : "")}{(g.locked ? "   password" : "")}{(ok ? "" : "   other version")}</size>", () => OnJoin(g), ok ? $"{g.at.Address}" + (g.at.Port != Wire.PORT ? ":" + g.at.Port : "") : "That game runs another version of Vegas Nights."); } if (onFinder.games.Count == 0) R("Looking for games ...", () => { }, "Games on this network appear here by themselves."); R("JOIN BY ADDRESS", () => Page("online.address")); R("BACK", () => Page("online")); break;
            case "online.address":
                menuHead.text = "JOIN BY ADDRESS"; E("ADDRESS", () => onAddr, s => { onAddr = s.Trim(); }, 64, OnAddrChar, false, "Like 192.168.1.20 or name.example.com:7777. Pasting works."); R("CONNECT", () => { if (Online.JoinTyped(onAddr)) Page("online.wait"); else OnlineMessage(Online.Status); }); R("BACK", () => Page("online")); ctlText.text = "The host finds the address under HOST A GAME.\n\nOver the internet it is the host's public address, and the host's router must pass UDP port 7777 on to that computer. Without a port in the address, 7777 is used."; break;
            case "online.wait": menuHead.text = "CONNECTING"; R("CANCEL", () => { Online.Close(null); Page("online"); }); ctlText.text = Online.Status; break;
            case "online.password": menuHead.text = "PASSWORD"; E("PASSWORD", () => onPass, s => onPass = s, 24, null, true, "Ask the host for it."); R("JOIN", () => { if (Online.net != null) { Online.net.GivePassword(onPass); Page("online.wait"); } else Page("online"); }); R("CANCEL", () => { Online.Close(null); Page("online"); }); ctlText.text = onMsg.Length > 0 ? onMsg : "This game is locked."; break;
            case "online.msg": menuHead.text = "ONLINE"; R("OK", () => Page(pauseMode ? "main" : "online")); ctlText.text = onMsg; break;
            case "online.players":
                menuHead.text = "PLAYERS"; if (Online.net != null) { onSeenPlayers = Online.net.Players; for (int i = 0; i < Wire.MAX && rows.Count < 8; i++) { var m = Online.net.members[i]; if (m == null) continue; int id = i; bool me = i == Online.Me; R($"<color=#{ColorUtility.ToHtmlStringRGB(Online.ColorOf(i))}>{m.name}</color>   <size=22>{(me ? "you" : m.ping + " ms")}{(i == 0 ? "   host" : "")}{(Online.net.Friend(i) ? "   crew" : "")}</size>", () => { if (!me) { onWho = id; Page("online.player"); } }, me ? null : "Give money, ask into the crew, send places" + (Online.Hosting ? ", or ask them to leave." : ".")); } if (Online.Invite >= 0) R("JOIN " + Online.net.NameOf(Online.Invite).ToUpperInvariant() + "'S CREW", () => { Online.Accept(); Page("online.players"); }); } R("BACK", () => Page("main")); break;
            case "online.player":
                {
                    var m = Online.net != null && onWho >= 0 ? Online.net.members[onWho] : null; if (m == null) { page = "online.players"; OnlinePage(page); return; } menuHead.text = m.name; int w = onWho; foreach (var (label, act) in Online.PlayerActions(w)) { if (label == "Wave" || rows.Count >= 7) continue; var a = act; R(label, () => { a(); Page("online.player"); }); } if (Online.Hosting) R("ASK THEM TO LEAVE", () => { Online.Kick(w); Page("online.players"); }, "They cannot come back for a minute."); R("BACK", () => Page("online.players")); break;
                }
            case "online.events":
                menuHead.text = "EVENTS AND RULES"; onSeenPhase = Online.act.phase; V("PVP", () => OnOff(Online.Pvp), d => Online.net?.SendRules(!Online.Pvp), "Whether players can hurt each other. Crews never can."); if (Online.act.phase == 0) { R("RACE TO MY WAYPOINT", () => { if (Online.StartRace()) G.SetPaused(false); else OnlineMessage(Online.Status); }, "Everybody in the game. Five seconds, then go. Set a waypoint on the map first."); R("THE VISITORS", () => { if (Online.StartSurvive()) G.SetPaused(false); }, "Six stars for everybody, three minutes. The last one standing wins."); } else R("STOP THE EVENT", () => { Online.net?.SendActStop(); G.SetPaused(false); }); R("BACK", () => Page("main")); break;
            default: page = "online"; OnlinePage(page); return;
        }
        mSel = Mathf.Clamp(mSel, 0, Mathf.Max(0, rows.Count - 1));
    }
    static string OnAddresses() { var b = new System.Text.StringBuilder(); foreach (var (ip, _) in NetHome.Nics) b.Append("<size=34>").Append(ip).Append(OnlineHostPort != Wire.PORT ? ":" + OnlineHostPort : "").Append("</size>\n"); return b.Length > 0 ? b.ToString().TrimEnd() : NetHome.Ready ? "no network found" : "..."; }
    void OnJoin(NetGame g) { if (g.version != Wire.VERSION) { OnlineMessage("That game runs another version of Vegas Nights."); return; } Online.Join(g.at.Address.ToString(), g.at.Port); Page("online.wait"); }
    public void OnlineMessage(string s) { onMsg = s ?? ""; if (!MenuOpen) { if (!Game.I.started) OpenMenu(false); else { Toast(onMsg.ToUpperInvariant(), GOLD); return; } } Page("online.msg"); }
    public void OnlineAskPassword(string why) { if (page == "online.password") { return; } if (!MenuOpen) OpenMenu(false); onMsg = why == "Wrong password." ? why : "This game is locked."; onPass = ""; Page("online.password"); }
    public void OnlineType(string s, bool clear = false) { if (clear) onEdit.text = ""; onEdit.Type(s); DrawMenu(); } public void OnlineEnd(bool keep = true) { if (onEditRow == null) return; var set = onEditSet; onEditRow = null; onEditSet = null; onEdit.End(); if (keep) set?.Invoke(onEdit.text); DrawMenu(); }
    void OnBack() { if (page == "online") { Page("main"); return; } if (page == "online.wait" || page == "online.password") { Online.Close(null); Page("online"); return; } Page(page == "online.player" ? "online.players" : page == "online.players" || page == "online.events" || page == "online.msg" && pauseMode ? "main" : "online"); }
    // called first in MenuTick; true: the keys were ours
    public bool OnlineMenuTick()
    {
        bool mine = MenuOpen && page.StartsWith("online"); if (!mine) { if (onFinder != null) { onFinder.Dispose(); onFinder = null; } if (onEditRow != null) OnlineEnd(false); return false; } var k = Keyboard.current;
        if (onEditRow != null) { if (k != null) { if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame) { Sfx.Play(Sfx.Click, .5f); OnlineEnd(); return true; } if (k.escapeKey.wasPressedThisFrame) { EscFrame = Time.frameCount; OnlineEnd(false); return true; } onEdit.Tick(); } DrawMenu(); return true; }
        if (page == "online.join" && onFinder != null) { onFinder.Tick(Wire.Now); if (onFinder.version != onFound) OnAgain(); } else if (page == "online.host" && Time.frameCount % 60 == 0) OnAgain(); else if (page == "online.wait") { if (!Online.Joining && !Online.On) { } else if (ctlText.text != Online.Status) ctlText.text = Online.Status; } else if (page == "online.players" && Online.net != null && (Online.net.Players != onSeenPlayers || Time.frameCount % 90 == 0)) OnAgain(); else if (page == "online.events") { if (Online.act.phase != onSeenPhase) OnAgain(); else DrawMenu(); } else if (page == "online.player" && (Online.net == null || onWho < 0 || Online.net.members[onWho] == null)) Page("online.players");
        if (k != null && k.escapeKey.wasPressedThisFrame) { EscFrame = Time.frameCount; Sfx.Play(Sfx.Click, .4f); OnBack(); return true; } return false;
    }
    void OnAgain() { int s = mSel; string p = page; Page(p); mSel = Mathf.Clamp(s, 0, Mathf.Max(0, rows.Count - 1)); DrawMenu(); }
    public string OnlineText => ctlText ? ctlText.text : ""; public string OnlineRow(int i) => i >= 0 && i < rows.Count ? rows[i].label : null; public void OnlineGo(string p) => Page(p);

    // ------------------------------------------------------------------ on the screen while playing
    class OnTag { public RectTransform root; public Text name, sub; public Image back, fill; public float a, seen, lookT; public bool open; public Image blip, pin; public Text pinName; }
    readonly OnTag[] onTags = new OnTag[Wire.MAX]; readonly List<Text> onLines = new List<Text>(); GameObject onRoot, onList, onActPanel, onResult; Image onInputBack; Text onInput, onListText, onListHead, onActText, onResultText; readonly List<(Image dot, Text t)> onPins = new List<(Image, Text)>(); bool onBuilt; public bool OnlineListOpen => onList && onList.activeSelf; public int OnlineTagsShown { get { int n = 0; foreach (var t in onTags) if (t != null && t.root.gameObject.activeSelf && t.a > .1f) n++; return n; } }
    void BuildOnline()
    {
        onBuilt = true; var C = new Vector2(.5f, .5f); onRoot = RT("online", gameRoot.transform, Vector2.zero, Vector2.one, C, Vector2.zero, Vector2.zero).gameObject;
        for (int i = 0; i < Wire.MAX; i++)
        {
            var t = new OnTag(); t.root = RT("tag", onRoot.transform, C, C, new Vector2(.5f, 0), Vector2.zero, new Vector2(200, 46)); t.name = T(t.root, "", fb, 22, TextAnchor.LowerCenter, Color.white, new Vector2(.5f, 0), new Vector2(0, 12), new Vector2(400, 28)); t.name.fontStyle = FontStyle.Bold; var ol = t.name.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, .6f); ol.effectDistance = new Vector2(1, -1); t.sub = T(t.root, "", fb, 17, TextAnchor.LowerCenter, new Color(1, 1, 1, .9f), new Vector2(.5f, 0), new Vector2(0, 40), new Vector2(400, 22)); t.back = Img(t.root, round, new Color(0, 0, 0, .6f), new Vector2(.5f, 0), new Vector2(0, 2), new Vector2(92, 8), Image.Type.Sliced); t.fill = Img(t.back.transform, round, GREEN, new Vector2(0, .5f), new Vector2(1, 0), new Vector2(90, 6), Image.Type.Sliced); t.fill.rectTransform.pivot = new Vector2(0, .5f); t.root.gameObject.SetActive(false);
            t.blip = Img(arrow.parent, circle, Color.white, C, Vector2.zero, new Vector2(14, 14)); t.blip.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f); t.blip.gameObject.SetActive(false); t.pin = Img(pinRoot, circle, Color.white, C, Vector2.zero, new Vector2(20, 20)); var po = t.pin.gameObject.AddComponent<Outline>(); po.effectColor = new Color(0, 0, 0, .85f); po.effectDistance = new Vector2(2, -2); t.pinName = T(t.pin.transform, "", fb, 18, TextAnchor.UpperCenter, Color.white, C, new Vector2(0, -26), new Vector2(260, 24)); t.pinName.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f); t.pin.gameObject.SetActive(false); onTags[i] = t;
        }
        for (int i = 0; i < 4; i++) { var d = Img(pinRoot, null, Online.CREW, C, Vector2.zero, new Vector2(18, 18)); d.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); var l = T(pinRoot, "", fb, 17, TextAnchor.UpperCenter, Color.white, C, Vector2.zero, new Vector2(260, 24)); d.gameObject.SetActive(false); l.gameObject.SetActive(false); onPins.Add((d, l)); }
        for (int i = 0; i < 7; i++) { var l = T(onRoot.transform, "", fb, 21, TextAnchor.LowerLeft, Color.white, new Vector2(0, 0), new Vector2(384, 244 + i * 27), new Vector2(760, 27)); l.supportRichText = true; l.horizontalOverflow = HorizontalWrapMode.Overflow; onLines.Add(l); }
        onInputBack = Img(onRoot.transform, round, new Color(0, 0, 0, .72f), new Vector2(0, 0), new Vector2(376, 198), new Vector2(760, 40), Image.Type.Sliced); onInput = T(onInputBack.transform, "", fb, 22, TextAnchor.MiddleLeft, Color.white, new Vector2(0, .5f), new Vector2(14, 0), new Vector2(732, 36), false); onInput.supportRichText = false; onInput.horizontalOverflow = HorizontalWrapMode.Overflow; onInputBack.gameObject.AddComponent<RectMask2D>(); onInputBack.gameObject.SetActive(false);
        var lp = Img(onRoot.transform, round, new Color(.04f, .04f, .055f, .9f), C, new Vector2(0, 90), new Vector2(760, 420), Image.Type.Sliced); onList = lp.gameObject; onListHead = T(lp.transform, "", fd, 34, TextAnchor.UpperLeft, GOLD, new Vector2(0, 1), new Vector2(34, -20), new Vector2(690, 44), false); onListText = T(lp.transform, "", fb, 22, TextAnchor.UpperLeft, Color.white, new Vector2(0, 1), new Vector2(34, -74), new Vector2(690, 330), false); onListText.lineSpacing = 1.35f; onListText.supportRichText = true; onList.SetActive(false);
        var ap = Img(onRoot.transform, round, new Color(0, 0, 0, .6f), new Vector2(.5f, 1), new Vector2(0, -74), new Vector2(560, 56), Image.Type.Sliced); onActPanel = ap.gameObject; onActText = T(ap.transform, "", fd, 30, TextAnchor.MiddleCenter, GOLD, C, Vector2.zero, new Vector2(540, 50), false); onActText.supportRichText = true; onActPanel.SetActive(false);
        var rp = Img(onRoot.transform, round, new Color(.04f, .04f, .055f, .88f), new Vector2(1, .5f), new Vector2(-40, 30), new Vector2(600, 330), Image.Type.Sliced); onResult = rp.gameObject; T(rp.transform, "RESULTS", fd, 36, TextAnchor.UpperCenter, GOLD, new Vector2(.5f, 1), new Vector2(0, -16), new Vector2(560, 44), false); onResultText = T(rp.transform, "", fb, 24, TextAnchor.UpperLeft, Color.white, new Vector2(0, 1), new Vector2(44, -70), new Vector2(530, 250), false); onResultText.lineSpacing = 1.2f; onResult.SetActive(false);
    }
    public void OnlineHide() { if (!onBuilt) return; onRoot.SetActive(false); foreach (var t in onTags) { t.root.gameObject.SetActive(false); t.blip.gameObject.SetActive(false); t.pin.gameObject.SetActive(false); } foreach (var (d, l) in onPins) { d.gameObject.SetActive(false); l.gameObject.SetActive(false); } }
    public void OnlineTick()
    {
        var G = Game.I; if (!Online.On || !G.started || Online.net == null) { if (onBuilt && onRoot.activeSelf) OnlineHide(); return; } if (!onBuilt) BuildOnline(); if (!onRoot.activeSelf) onRoot.SetActive(true); float dt = Time.unscaledDeltaTime; OnTags(G, dt); OnChat(); OnPlayers(); OnEvent(); OnMaps(G);
    }
    void OnTags(Game G, float dt)
    {
        var cam = G.cam.transform; for (int i = 0; i < Wire.MAX; i++)
        {
            var t = onTags[i]; var b = Online.bodies[i]; bool on = b && b.shown && !MapOpen && Online.net.members[i] != null; float want = 0; Vector2 sp = default;
            if (on)
            {
                var m = Online.net.members[i]; bool friend = Online.net.Friend(i); var at = b.Down ? b.Chest + Vector3.up * .55f : b.Head + Vector3.up * (b.Ride ? .55f : .36f); float d = Vector3.Distance(cam.position, at), reach = friend ? 400 : Online.Pvp ? 75 : 160; t.lookT -= dt; if (t.lookT <= 0) { t.lookT = .16f + i * .01f; t.open = !Physics.Linecast(cam.position, at, Game.GroundMask, QueryTriggerInteraction.Ignore); }
                want = Mathf.Clamp01((reach - d) / (reach * .35f)) * (t.open ? 1 : friend ? .45f : 0); if (b.now.Is(NetBit.HIDDEN)) want = 0; on = NpcOnScreen(at, out sp); if (on && (want > 0 || t.a > .02f))
                {
                    bool near = Online.target == b && !Talking; string n = m.name; if (t.name.text != n) t.name.text = n; string sub = near ? "<b>Y</b>" : b.now.Is(NetBit.TYPING) ? "..." : b.now.Is(NetBit.DEAD) ? "down" : b.now.Is(NetBit.SAFE) ? "safe for a moment" : b.now.Is(NetBit.MENU) ? "in the menu" : ""; if (!near && b.now.stars > 0) sub = (sub.Length > 0 ? sub + "  " : "") + "<color=#ff4d5e>" + new string('\u2605', Mathf.Min(6, (int)b.now.stars)) + "</color>"; if (t.sub.text != sub) t.sub.text = sub; float hp = Mathf.Clamp01(b.now.hp / 100f); t.fill.rectTransform.sizeDelta = new Vector2(Mathf.Max(3, 90 * hp), 6); var c = Online.ColorOf(i); t.name.color = new Color(c.r, c.g, c.b, t.a); t.sub.color = new Color(1, 1, 1, t.a * .9f); t.back.color = new Color(0, 0, 0, .6f * t.a); t.fill.color = hp > .35f ? new Color(.45f, 1, .55f, t.a) : new Color(1, .35f, .3f, t.a); float s = Mathf.Lerp(1.05f, .62f, Mathf.Clamp01((d - 5) / 60)); t.root.localScale = new Vector3(s, s, 1); t.root.anchoredPosition = sp;
                }
            }
            t.a = Mathf.MoveTowards(t.a, on ? want : 0, dt * 5); bool show = on && t.a > .02f; if (t.root.gameObject.activeSelf != show) t.root.gameObject.SetActive(show);
        }
    }
    void OnChat()
    {
        bool typing = Online.Typing; double now = Wire.Now; int k = Online.lines.Count - 1; for (int i = 0; i < onLines.Count; i++) { var l = onLines[i]; int j = k - i; float a = 0; if (j >= 0 && !Talking) { var x = Online.lines[j]; a = typing ? 1 : Mathf.Clamp01((float)(11 - (now - x.at)) / 1.5f); if (a > 0) { if (l.text != x.text) l.text = x.text; l.color = new Color(x.c.r, x.c.g, x.c.b, a); } } if (l.enabled != a > 0) l.enabled = a > 0; }
        if (onInputBack.gameObject.activeSelf != typing) onInputBack.gameObject.SetActive(typing); if (typing) { string s = Online.chat.text; if (s.Length > 62) s = "..." + s.Substring(s.Length - 60); onInput.text = "Say:  " + s + (Mathf.Repeat(Time.unscaledTime * 2, 1) < .5f ? "_" : ""); }
    }
    void OnPlayers()
    {
        var G = Game.I; var k = Keyboard.current; bool show = k != null && k.tabKey.isPressed && !G.menu && !G.paused && !MapOpen && !Phone.IsOpen && !Talking; if (onList.activeSelf != show) onList.SetActive(show); if (!show) return; var n = Online.net; string head = $"{n.game}     {n.Players}/{Wire.MAX}"; if (onListHead.text != head) onListHead.text = head;
        var b = new System.Text.StringBuilder(); for (int i = 0; i < Wire.MAX; i++) { var m = n.members[i]; if (m == null) continue; bool me = i == Online.Me; string what = me ? "you" : !m.posed ? "coming in" : m.pose.Is(NetBit.DEAD) ? "down" : m.pose.car != 0 ? m.pose.seat == 0 ? "driving" : "riding along" : m.pose.Is(NetBit.SWIM) ? "swimming" : "on foot"; b.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Online.ColorOf(i))}><b>{m.name}</b></color>   <color=#ffffffaa>{what}{(i == 0 ? ", host" : "")}{(n.Friend(i) ? ", crew" : "")}{(i == 0 || me && Online.Hosting ? "" : $", {(me ? Mathf.RoundToInt(n.Ping * 1000) : m.ping)} ms")}     {m.kills} {(m.kills == 1 ? "kill" : "kills")}, {m.deaths} {(m.deaths == 1 ? "death" : "deaths")}</color>\n"); }
        string s = b.ToString(); if (onListText.text != s) onListText.text = s;
    }
    void OnEvent()
    {
        var a = Online.act; bool on = a.phase == 1 || a.phase == 2; if (onActPanel.activeSelf != on) onActPanel.SetActive(on); if (on) { int t = Mathf.Max(0, (int)(Wire.Now - Online.actAt)), open = 0; for (int i = 0; i < a.n; i++) if (!a.done[i]) open++; string s = a.phase == 1 ? a.kind == 1 ? "RACE" : "THE VISITORS" : a.kind == 1 ? $"RACE   {t / 60}:{t % 60:00}   <size=22>{a.n - open} of {a.n} there</size>" : $"STAY ALIVE   {t / 60}:{t % 60:00}   <size=22>{open} standing</size>"; if (onActText.text != s) onActText.text = s; }
        bool res = a.phase == 3 && Online.Result != null; if (onResult.activeSelf != res) onResult.SetActive(res); if (res && onResultText.text != Online.Result) { onResultText.text = Online.Result; ((RectTransform)onResult.transform).sizeDelta = new Vector2(600, 100 + a.n * 36); }
    }
    // everybody on both maps: crews always; with PvP on, the others only when they are close or have just fired
    void OnMaps(Game G)
    {
        var mc = G.mapCam; bool big = MapOpen; float fl = .5f + .5f * Mathf.Sin(Time.unscaledTime * 6); for (int i = 0; i < Wire.MAX; i++)
        {
            var t = onTags[i]; var b = Online.bodies[i]; bool on = b && b.shown && Online.net.members[i] != null; bool friend = on && Online.net.Friend(i); float d = on ? (b.At - G.PlayerPos).magnitude : 0; bool fired = on && Wire.Now - Online.fired[i] < 4; if (on && Online.Pvp && !friend && d > 260 && !fired) on = false; if (on && b.now.Is(NetBit.DEAD) && !friend) on = false; var c = on ? Online.ColorOf(i) : Color.white; if (fired && !friend) c = Color.Lerp(c, new Color(1, .2f, .2f), fl);
            bool mini = on && mc && !big; Vector2 q = default; if (mini) { var v = mc.WorldToViewportPoint(b.At); q = new Vector2(v.x - .5f, v.y - .5f); float mx = Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)); if (mx > .47f) { if (friend || !Online.Pvp) q *= .46f / mx; else mini = false; } } if (t.blip.gameObject.activeSelf != mini) t.blip.gameObject.SetActive(mini); if (mini) { t.blip.color = c; float sz = friend ? 15 : 13; t.blip.rectTransform.sizeDelta = new Vector2(sz, sz); t.blip.rectTransform.anchoredPosition = q * 320; }
            bool pin = on && big; Vector2 mp = default; if (pin) { mp = MapPos(b.At); pin = Seen(mp, 30); } if (t.pin.gameObject.activeSelf != pin) t.pin.gameObject.SetActive(pin); if (pin) { t.pin.color = c; t.pin.rectTransform.anchoredPosition = mp; string n = Online.net.NameOf(i); if (t.pinName.text != n) t.pinName.text = n; t.pin.transform.SetAsLastSibling(); }
        }
        // places somebody has sent
        for (int i = 0; i < onPins.Count; i++) { var (dot, l) = onPins[i]; bool on = big && i < Online.pings.Count; Vector2 q = default; if (on) { q = MapPos(Online.pings[i].p); on = Seen(q, 30); } if (dot.gameObject.activeSelf != on) { dot.gameObject.SetActive(on); l.gameObject.SetActive(on); } if (!on) continue; dot.rectTransform.anchoredPosition = q; dot.rectTransform.localScale = Vector3.one * (1 + .2f * fl); l.rectTransform.anchoredPosition = q + new Vector2(0, -24); if (l.text != Online.pings[i].label) l.text = Online.pings[i].label; }
    }
}
