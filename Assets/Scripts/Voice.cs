using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Spoken lines. Every line without blanks has a recording per voice, made by Tools/voice_make.py with an open-source voice engine:
// Resources/Voices/<group>/<key>. Groups: you, the people of the story, and m / f for everybody else (each of them a little higher or
// lower, so they do not all sound alike).
public static class Voice
{
    static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(); static readonly List<VoiceOut> outs = new List<VoiceOut>(); static VoiceOut line;
    static readonly Dictionary<string, string> CAST = new Dictionary<string, string> { ["You"] = "you", ["Rafe"] = "you", ["Mari Quintero"] = "mari", ["Mari"] = "mari", ["Theo Lang"] = "theo", ["Theo"] = "theo", ["Vivian Cross"] = "vivian", ["Vivian"] = "vivian", ["Detective Boyd"] = "boyd", ["Boyd"] = "boyd", ["Dr. Ines Okafor"] = "ines", ["Ines"] = "ines", ["Gil Marsh"] = "gil", ["Gil"] = "gil" };
    static readonly HashSet<string> WOMEN = new HashSet<string> { "mari", "vivian", "ines", "f", "Emergency", "Dispatch", "Rattlesnake Cabs", "Fire Department", "Auntie Nightshade", "Kid Static", "Dot Bolt" };
    public static int Played;
    // FNV-1a over the UTF-8 text, as in Tools/voice_lines.py
    public static string Key(string t) { uint h = 2166136261; foreach (byte b in Encoding.UTF8.GetBytes(t.Trim())) { h ^= b; h *= 16777619; } return h.ToString("x8"); }
    public static AudioClip Find(string group, string text) { string p = group + "/" + Key(text); if (!clips.TryGetValue(p, out var c)) clips[p] = c = Resources.Load<AudioClip>("Voices/" + p); return c; }
    static int Hash(string s) { int h = 17; foreach (char c in s) h = h * 31 + c; return h & 0x7fffffff; }
    static float Own(string who) => .93f + Hash(who ?? "") % 100 * .0016f;
    static VoiceOut Out() { foreach (var o in outs) if (o && !o.Busy) return o; if (outs.Count >= 8) { VoiceOut old = null; foreach (var o in outs) if (o && o != line && (old == null || o.since < old.since)) old = o; return old; } var g = new GameObject("voice").AddComponent<VoiceOut>(); outs.Add(g); return g; }
    // a subtitle or a conversation: plain, close, one at a time (through the telephone when you are on a call). Returns how long it takes
    public static float Line(string who, string text)
    {
        Hush(); if (!Options.Voices || string.IsNullOrEmpty(text)) return 0; string g = who != null && CAST.TryGetValue(who, out var id) ? id : null; bool female = WOMEN.Contains(g ?? who ?? ""); Person q = null; if (g == null && who != null) { q = Talk.ped && Talk.ped.who != null && who.StartsWith(Talk.ped.who.First) ? Talk.ped.who : Npcs.people.Find(x => x.name == who || x.First == who); if (q != null) female = q.female; else if (Talk.ped && Talk.Active) female = PeopleLook.Female(Talk.ped.body.variant); else foreach (var c in Contacts.all) if (c.name == who) female = c.female; }
        var clip = (g != null ? Find(g, text) : null) ?? Find(female ? "f" : "m", text); if (!clip) return 0; line = Out(); if (!line) return 0; float pitch = g != null ? 1 : Own(q != null ? q.id : who); Transform at = Talk.Active && Talk.ped && g == null ? Talk.ped.body.Bone("head") : null; line.Play(clip, at, pitch, at ? .95f : .85f, PhoneCall.Busy && !Talk.Active, true); Played++; if (g == "you") Online.Said(text); var face = g == "you" ? Game.I.player.body : at ? Talk.ped.body : q != null && q.Alive ? q.ped.body : Story.Face(who); if (face) Mouth.Talk(face, line.Source); return clip.length / pitch;
    }
    // somebody in the street calls something out
    public static void Bark(Ped p, string text)
    {
        if (!Options.Voices || !p || p.Alien || string.IsNullOrEmpty(text)) return; var cam = Game.I.cam; if (!cam || (cam.transform.position - p.transform.position).sqrMagnitude > 40 * 40) return; var clip = Find(PeopleLook.Female(p.body.variant) ? "f" : "m", text); if (!clip) return; foreach (var x in outs) if (x && x.Busy && x.who == p) return; var o = Out(); if (!o) return; o.who = p; o.Play(clip, p.body.Bone("head"), Own(p.who != null ? p.who.id : p.lookSeed.ToString()), 1, false, false); Mouth.Talk(p.body, o.Source); Played++;
    }
    public static void Hush() { if (line) line.Stop(); line = null; }

    // ------------------------------------------------------------------ what the player says by himself
    static VoiceOut mine; static float quiet; static readonly Dictionary<string, float> last = new Dictionary<string, float>(); static int wanted, aliens, clip0; static float hp, carHp, boomT; static Car car0; static bool flew, reload0;
    public static void Init() { Bus.on -= OnBus; Bus.on += OnBus; last.Clear(); quiet = 4; wanted = 0; aliens = 0; hp = 100; car0 = null; }
    static void OnBus(string e, object a)
    {
        var G = Game.I; if (!G || !G.started || !G.player) return;
        if (e == "boom" && a is Vector3 p && (p - G.PlayerPos).sqrMagnitude < 34 * 34) Me("me.boom", .3f, 24); else if (e == "robbed") Me("me.rich", .6f, 20, .8f); else if (e == "rare.found") Me("me.found", 1, 60); else if (e == "ped.killed" && a is Ped q && !q.Alien && G.player.gun != Gun.Fists && Time.time - G.player.lastShot < 1.5f && (q.transform.position - G.PlayerPos).sqrMagnitude < 40 * 40) Me("me.kill", .22f, 16, .5f);
    }
    // one of the player's own lines: how likely, and not again for that many seconds
    public static bool Me(string key, float chance = 1, float again = 10, float delay = 0)
    {
        var G = Game.I; if (!Options.Voices || !G || !G.player || G.busy || G.paused || G.hud.Talking || G.hud.Speaking || quiet > 0 || Random.value > chance || last.TryGetValue(key, out float t) && Time.time - t < again || !Lines.Has(key)) return false;
        var text = Lines.Get(key); var clip = Find("you", text); if (!clip) return false; last[key] = Time.time; quiet = 2.2f + clip.length; if (!mine) mine = new GameObject("my voice").AddComponent<VoiceOut>(); mine.Play(clip, null, 1, .9f, false, true, delay); Mouth.Talk(G.player.body, mine.Source); Played++; Online.Said(text); return true;
    }
    public static void Tick(float dt)
    {
        var G = Game.I; if (!G || !G.player || !G.started) return; quiet -= dt; var p = G.player;
        if (G.wanted != wanted) { if (G.wanted == 0) Me("me.free", .8f, 20, .6f); else if (G.wanted >= 6 && wanted < 6) Me("me.six", 1, 30, 2.5f); else if (G.wanted >= 5 && wanted < 5) Me("me.five", 1, 30, .8f); else if (G.wanted >= 3 && wanted < 3) Me("me.three", .9f, 30, .8f); else if (wanted == 0) Me("me.wanted", .8f, 20, .5f); wanted = G.wanted; }
        if (G.health < hp - 9 && G.health > 0) Me("me.hurt", .55f, 9); hp = G.health; if (Aliens.killed > aliens) Me("me.alien", .4f, 12, .4f); aliens = Aliens.killed;
        var c = p.Driving ? p.car : null; if (c) { if (c == car0 && c.health < carHp - 14) Me("me.crash", .5f, 14); carHp = c.health; bool fly = c.thr && c.thr.lift && !Physics.Raycast(c.transform.position, Vector3.down, 7, Game.GroundMask); if (fly && !flew) Me("me.fly", 1, 45); flew = fly; } car0 = c;
        bool r = p.Reloading; if (r && !reload0 && clip0 == 0) Me("me.reload", .35f, 14); reload0 = r; if (!r) clip0 = p.clip[(int)p.gun];
    }
}
public class VoiceOut : MonoBehaviour
{
    AudioSource s; public AudioSource Source => s; AudioHighPassFilter hp; AudioLowPassFilter lp; Transform at; public Ped who; public float since; public bool Busy => s && s.isPlaying;
    void Awake() { s = gameObject.AddComponent<AudioSource>(); s.playOnAwake = false; s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = 2.2f; s.maxDistance = 45; s.dopplerLevel = 0; hp = gameObject.AddComponent<AudioHighPassFilter>(); hp.cutoffFrequency = 420; lp = gameObject.AddComponent<AudioLowPassFilter>(); lp.cutoffFrequency = 3300; }
    public void Play(AudioClip c, Transform t, float pitch, float vol, bool phone, bool front, float delay = 0) { at = t; since = Time.unscaledTime; hp.enabled = lp.enabled = phone; s.Stop(); s.clip = c; s.pitch = pitch; s.volume = vol; s.spatialBlend = t ? (front ? .55f : 1) : 0; s.priority = front ? 20 : 70; s.ignoreListenerPause = front; if (t) transform.position = t.position; if (delay > 0) s.PlayDelayed(delay); else s.Play(); if (!front && who == null) who = null; }
    public void Stop() { if (s) s.Stop(); who = null; }
    // dead people stop talking
    void LateUpdate() { if (at) transform.position = at.position; if (who && who.Dead && s.isPlaying) { s.Stop(); who = null; } if (!s.isPlaying) who = null; }
}
