using System;
using System.Collections.Generic;
using UnityEngine;

// What happens in the city, for anybody who wants to know (story, social app, friends, test): Bus.Emit("robbed", info).
//   robbed RobInfo · photo PhotoInfo · call Contact · taxi.arrived Car · taxi.done Car · service.arrived string · ped.killed Ped · ped.hurt Ped
//   friend.new Contact · enemy.new Contact · date.done Contact · crime string · boom Vector3 · stars int · aliens.begin · aliens.end bool(won)
//   rare.found · car.entered Car · store.bought string · post Post · mission.done string
public static class Bus
{
    public static event Action<string, object> on;
    public static void Emit(string e, object a = null) { if (on == null) return; foreach (Action<string, object> f in on.GetInvocationList()) try { f(e, a); } catch (Exception x) { Debug.LogException(x); } }
    public static void Clear() { on = null; }
}
public class RobInfo { public string place, kind; public int amount; public Vector3 pos; public bool clean; }
public class PhotoInfo { public Texture2D tex; public string file; public Vector3 pos; public string place; public bool selfie; public readonly List<string> subjects = new List<string>(); }

// Everybody in the phone. Services, friends, dates, enemies and story people are all contacts; whoever creates one decides what
// calling and the extra buttons do. Nothing here knows about the phone's screen.
public class Msg { public string text; public bool mine; public float hour; public Texture2D photo; }
public class Contact
{
    public string id, name, kind = "person";      // service, person, story, shop
    public Color color = Color.gray; public bool female; public int relation, love; public bool hidden, dead;      // relation and love: -100 .. 100 / 0 .. 100
    public Func<string> status;                     // short line under the name ("10 min away", "Dating", "Wants you dead")
    public Action<Contact> onCall;                  // what happens when the call is answered; null = nobody picks up
    public Func<Contact, List<(string label, Action act)>> options;      // extra buttons during a call / on the contact page
    public readonly List<Msg> messages = new List<Msg>(); public int unread;
    public override string ToString() => name;
}
public static class Contacts
{
    public static readonly List<Contact> all = new List<Contact>(); public static event Action changed;
    public static Contact Get(string id) => all.Find(c => c.id == id);
    public static Contact Add(Contact c) { var o = Get(c.id); if (o != null) return o; all.Add(c); Changed(); return c; }
    public static void Remove(string id) { all.RemoveAll(c => c.id == id); Changed(); }
    public static void Changed() { changed?.Invoke(); }
    // a text message arrives: kept in the thread, shown as a notification
    public static void Receive(Contact c, string text, Texture2D photo = null) { if (c == null) return; c.messages.Add(new Msg { text = text, hour = Game.I ? Game.I.timeOfDay : 0, photo = photo }); c.unread++; Notify.Push(c.name, text, c.color); Bus.Emit("message", c); Changed(); }
    public static void Sent(Contact c, string text, Texture2D photo = null) { c.messages.Add(new Msg { text = text, mine = true, hour = Game.I ? Game.I.timeOfDay : 0, photo = photo }); Changed(); }
    public static int Unread { get { int n = 0; foreach (var c in all) n += c.unread; return n; } }
    public static void Reset() { all.Clear(); changed = null; }
}

// Small notifications that slide in above the minimap.
public static class Notify
{
    public class Item { public string title, text; public Color color; public float t; } public static readonly List<Item> items = new List<Item>();
    public static void Push(string title, string text, Color? color = null) { items.Add(new Item { title = title, text = text, color = color ?? new Color(1, .82f, .48f), t = 5.5f }); if (items.Count > 3) items.RemoveAt(0); Sfx.Play(Sfx.Chime, .35f, 1.5f); }
}

// The social app's feed. Anything in the game may post; the phone shows it.
public class Post { public string author, handle, text; public Color color; public Texture2D photo; public float hour; public int likes; public bool mine, liked; public readonly List<(string who, string text)> comments = new List<(string, string)>(); }
public static class Feed
{
    public static readonly List<Post> posts = new List<Post>(); public static int followers = 12; public static event Action changed;
    public static Post Add(Post p) { if (Game.I) p.hour = Game.I.timeOfDay; posts.Insert(0, p); if (posts.Count > 120) posts.RemoveAt(posts.Count - 1); Bus.Emit("post", p); changed?.Invoke(); return p; }
    public static void Changed() => changed?.Invoke(); public static void Reset() { posts.Clear(); followers = 12; changed = null; }
}

public enum GameMode { Free, Story, Online }
// What is remembered between sessions (one slot per mode).
[Serializable] public class SaveData
{
    public int version = 1, money = 2500, mission, followers = 12, storyV; public bool started, roadster, jet; public float hour = 17.25f; public List<string> done = new List<string>(); public List<SavedContact> people = new List<SavedContact>(); public bool monkeyGang; public List<int> golden = new List<int>(); public List<string> eggs = new List<string>(); public List<string> goods = new List<string>(), homes = new List<string>(), cars = new List<string>(), shares = new List<string>(), work = new List<string>(), pc = new List<string>(), market = new List<string>(), armor = new List<string>(), mods = new List<string>(); public int[] ammo = new int[8]; public bool[] has = new bool[8];
}
[Serializable] public class SavedContact { public string id, name, data; public bool female; public int relation, love; }
public static class Save
{
    public static GameMode mode = GameMode.Free; public static SaveData data = new SaveData(); static string Key => "vegas.save." + mode; public static event Action<SaveData> writing, reading;
    public static bool Exists(GameMode m) => !Gfx.testing && PlayerPrefs.HasKey("vegas.save." + m);
    public static void Load(GameMode m, bool fresh) { mode = m; data = !fresh && Exists(m) ? JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(Key)) ?? new SaveData() : new SaveData(); reading?.Invoke(data); }
    public static void Write() { if (Gfx.testing) return; data.started = true; writing?.Invoke(data); PlayerPrefs.SetString(Key, JsonUtility.ToJson(data)); PlayerPrefs.Save(); }
    public static void Reset() { writing = reading = null; }
}

// Options that are not graphics quality.
public static class Options
{
    // the map: the island (the player's own map) or the old city. Tests use the old city unless -island is given.
    static int map = -1; public static bool Island { get { if (map < 0) map = Gfx.testing ? (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-island") >= 0 ? 1 : 0) : PlayerPrefs.GetInt("vegas.map", 1); return map > 0; } set { map = value ? 1 : 0; if (!Gfx.testing) { PlayerPrefs.SetInt("vegas.map", map); PlayerPrefs.Save(); } } }
    static int gore = -1; public static int Gore { get { if (gore < 0) gore = Gfx.testing ? 2 : PlayerPrefs.GetInt("vegas.gore", 2); return gore; } set { gore = Mathf.Clamp(value, 0, 2); if (!Gfx.testing) PlayerPrefs.SetInt("vegas.gore", gore); } }      // 0 off, 1 blood, 2 full
    static float mouse = -1; public static float Mouse { get { if (mouse < 0) mouse = Gfx.testing ? 1 : PlayerPrefs.GetFloat("vegas.mouse", 1); return mouse; } set { mouse = value; if (!Gfx.testing) PlayerPrefs.SetFloat("vegas.mouse", value); } }
    public static float Volume { set { AudioListener.volume = value; if (!Gfx.testing) PlayerPrefs.SetFloat("vegas.volume", value); } } public static void LoadVolume() { AudioListener.volume = Gfx.testing ? 1 : PlayerPrefs.GetFloat("vegas.volume", 1); }
    static int vo = -1; public static bool Voices { get { if (vo < 0) vo = Gfx.testing ? 1 : PlayerPrefs.GetInt("vegas.voices", 1); return vo > 0; } set { vo = value ? 1 : 0; if (!value) Voice.Hush(); if (!Gfx.testing) PlayerPrefs.SetInt("vegas.voices", vo); } }
    static int rt = -1; public static bool RayTracing { get { if (rt < 0) rt = Gfx.testing ? 0 : PlayerPrefs.GetInt("vegas.rt", 0); return rt > 0; } set { rt = value ? 1 : 0; if (!Gfx.testing) PlayerPrefs.SetInt("vegas.rt", rt); } }
}
