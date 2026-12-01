using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

// The newspaper: three pictures a shift, taken with the phone. What is in a picture decides; close and alone in the frame is better.
public class PhotoShift : JobShift
{
    class Want { public string text, hint; public Func<PhotoInfo, float> fit; public Vector3? at; public bool done; public float q; public int pay; }
    static readonly string[] BRIEF = { "Three pictures by the deadline. Surprise me.", "I need something for page one. Go.", "Today: the city, and what is wrong with it." };
    static readonly string[] GREAT = { "That is page one!", "Print it big. Good eye.", "I can smell it. Wonderful." };
    static readonly string[] FINE = { "We can use that.", "Page six. Fine.", "It will do." };
    static readonly string[] POOR = { "I have seen sharper potatoes.", "What am I looking at?" };
    readonly List<Want> wants = new List<Want>(); int shots; Vector3 paper; bool back; float tell;
    static bool Has(PhotoInfo p, params string[] w) { foreach (var s in p.subjects) { var l = s.ToLowerInvariant(); foreach (var x in w) if (l.Contains(x)) return true; } return false; }
    Want W(string t, string hint, int pay, Func<PhotoInfo, float> f, Vector3? at = null) => new Want { text = t, hint = hint, pay = pay, fit = f, at = at };
    public override void Begin()
    {
        var pool = new List<Want> { W("A police car", "Any patrol car will do. No crime needed.", 70, p => Has(p, "police") ? 1 : 0), W("A taxi or a limousine", "For the traffic page.", 50, p => Has(p, "taxi", "cab", "limo") ? 1 : CarIn(p, CarType.Taxi) ? .9f : 0), W("A sports car", "For the page with the dreams.", 60, p => Has(p, "sports car", "roadster") ? 1 : CarIn(p, CarType.Sport) ? .9f : 0), W("A crowd", "As many people as you can get into one picture.", 70, p => { int n = People(p); return Has(p, "crowd") ? 1 : n >= 6 ? .9f : n >= 4 ? .7f : n >= 2 ? .4f : 0; }), W("Somebody's portrait", "One person, close, looking at you.", 65, p => Portrait(p)), W("The sky over the city", "Sunset, or the lights at night.", 55, p => Has(p, "sunset", "lights", "skyline") ? 1 : G.timeOfDay > 18 || G.timeOfDay < 6 ? .55f : 0), W("Yourself at work", "A selfie, for the page about us.", 45, p => p.selfie ? 1 : 0) };
        var sp = World.spawn; pool.Add(W("The giant sphere", "Everybody loves the sphere.", 60, p => Has(p, "sphere") ? 1 : 0, World.sphereCentre)); if (World.ferris) pool.Add(W("The big wheel", "From below, please.", 60, p => Has(p, "wheel", "ferris") ? 1 : 0, World.ferris.position)); if (World.jets.Count > 0) pool.Add(W("The fountains", "While they dance.", 60, p => Has(p, "fountain") ? 1 : 0, World.jets[0].position)); StoreSpot cas = null; foreach (var s in World.stores) if (s.kind == StoreKind.Casino && (cas == null || (s.pos - Place.pos).sqrMagnitude < (cas.pos - Place.pos).sqrMagnitude)) cas = s; if (cas != null) { var c = cas; pool.Add(W($"The front of {c.name}", "Sign and door, in one picture.", 60, p => Has(p, c.name.ToLowerInvariant()) || Dist(p.pos, c.pos) < 45 && Looks(c.pos + Vector3.up * 6) ? 1 : 0, c.pos)); } pool.Add(W("The hospital", "We have a story about the waiting room.", 55, p => Has(p, "hospital") || Dist(p.pos, World.hospital) < 60 && Looks(World.hospital + Vector3.up * 4) ? 1 : 0, World.hospital)); pool.Add(W("Police headquarters", "The building. Not the cells.", 65, p => Has(p, "police headquarters") || Dist(p.pos, World.policeHQ) < 60 && Looks(World.policeHQ + Vector3.up * 4) ? 1 : 0, World.policeHQ)); if (Lvl >= 2) { pool.Add(W("An ambulance or a fire truck", "Follow the sirens. Or call one.", 110, p => Has(p, "ambulance", "fire truck") ? 1 : CarIn(p, CarType.Ambulance) || CarIn(p, CarType.FireTruck) ? .9f : 0)); pool.Add(W("Two people in love", "Happy ones. It is for page one.", 95, p => People(p) >= 2 ? .75f : 0)); }
        int n = Lvl >= 4 ? 4 : 3; var near = pool.FindAll(w => w.at == null || Dist(w.at.Value, Place.pos) < 2600); while (wants.Count < n && near.Count > 0) { var w = near[Random.Range(0, near.Count)]; near.Remove(w); if (w.at.HasValue && wants.FindAll(x => x.at.HasValue).Count >= 2) continue; wants.Add(w); } planned = wants.Count; paper = Place.In; Say(job.person, Pick(BRIEF)); Goal();
    }
    static bool CarIn(PhotoInfo p, CarType t) { var G = Game.I; foreach (var c in Car.all) if (c && c.type == t && (c.transform.position - p.pos).sqrMagnitude < 45 * 45 && G.NpcSees(c.transform.position + Vector3.up) && Clear(c.transform.position + Vector3.up)) return true; return false; }
    static bool Clear(Vector3 at) { var c = Game.I.cam.transform.position; var d = at - c; return !Physics.Raycast(c, d.normalized, Mathf.Max(.1f, d.magnitude - 2.5f), Game.GroundMask, QueryTriggerInteraction.Ignore); }
    static bool Looks(Vector3 at) { var G = Game.I; var v = G.cam.WorldToViewportPoint(at); return v.z > 1 && v.x > .05f && v.x < .95f && v.y > .02f && v.y < .98f; }
    static int People(PhotoInfo p) { int n = 0; var G = Game.I; foreach (var q in Ped.all) if (q && !q.Dead && (q.transform.position - p.pos).sqrMagnitude < 26 * 26 && Looks(q.transform.position + Vector3.up * 1.4f) && Clear(q.transform.position + Vector3.up * 1.4f)) n++; return n; }
    static float Portrait(PhotoInfo p) { float best = 0; if (p.selfie) return 0; foreach (var q in Ped.all) { if (!q || q.Dead) continue; float d = (q.transform.position - p.pos).magnitude; if (d > 6 || !Looks(q.transform.position + Vector3.up * 1.6f) || !Clear(q.transform.position + Vector3.up * 1.6f)) continue; float s = Mathf.Clamp01(1.25f - d / 6); if (Vector3.Dot(q.transform.forward, (p.pos - q.transform.position).normalized) < .2f) s *= .6f; best = Mathf.Max(best, s); } return best; }
    void Goal() { int i = 0; foreach (var w in wants) { i++; if (w.done || !w.at.HasValue) Unmark("w" + i); else Mark("w" + i, w.text, w.at.Value, i.ToString()); } var g = wants.Find(w => !w.done && w.at.HasValue); if (g != null) Gps.Set(g.at.Value); if (wants.TrueForAll(w => w.done)) { back = true; Mark("paper", "The Daily Dune", paper, "D", true); } }
    public override void Heard(string e, object a)
    {
        if (e != "photo" || !(a is PhotoInfo p) || back) return; shots++; Want best = null; float bq = 0; foreach (var w in wants) if (!w.done) { float f = w.fit(p); if (f > bq) { bq = f; best = w; } } if (best == null || bq < .35f) { tell = 2; Say(job.person, Pick(POOR)); return; } float extra = p.subjects.Count >= 3 && best.text != "Somebody's portrait" ? .1f : 0; best.q = Mathf.Clamp01(bq - .08f + extra); best.done = true; Task(best.q, best.pay, best.q > .9f ? 25 : 0, best.text); Say(job.person, best.q > .85f ? Pick(GREAT) : Pick(FINE)); if (best.q > .85f && p.tex) { Feed.Add(new Post { author = "The Daily Dune", handle = "@dailydune", text = best.text + ". Picture: our newest eye.", color = job.color, photo = p.tex, likes = Random.Range(40, 900) }); Feed.followers += 3; } Goal();
    }
    public override void Tick(float dt)
    {
        bar = left / Mathf.Max(1, span); barText = "deadline"; if (back) { line = "Back to the office"; sub = "Hand in the pictures, or the deadline does it."; if (Dist(P.transform.position, paper) < 4) { left = 0; tips += 15; Good("In person: +$15"); } return; }
        line = $"Pictures: {wants.FindAll(w => w.done).Count} of {wants.Count}"; sub = ""; foreach (var w in wants) if (!w.done) { sub += (sub == "" ? "" : "\n") + w.text; if (sub.Split('\n').Length >= 2) break; } if (tell > 0) tell -= dt; var nx = wants.Find(w => !w.done); if (nx != null && !PhotoCamOn && OnFoot) JobUI.Tag(P.transform.position + Vector3.up * 2.15f, nx.hint, JobUI.SOFT, 17, 30);
    }
    static bool PhotoCamOn => PhoneCam.On; public override float Quality { get { float s = 0; foreach (var w in wants) s += w.done ? w.q : 0; return wants.Count > 0 ? s / wants.Count : 0; } }
    public override IEnumerator Demo(bool well)
    {
        foreach (var w in wants.ToArray()) { if (!well) { Heard("photo", new PhotoInfo { pos = P.transform.position }); yield return Sec(.4f); continue; } w.q = .95f; w.done = true; Task(.95f, w.pay, 25, w.text); Goal(); yield return Sec(.3f); } if (well) { Stand(paper, 0); yield return Sec(.6f); } else left = 0; yield return Sec(.3f);
    }
}
