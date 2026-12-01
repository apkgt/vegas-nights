using UnityEngine;

// Holding a person in front of you: H takes hold of somebody next to you, H again shoves them away. They walk along, take most of the bullets
// that come from the front, and you keep one hand free for a pistol.
[DefaultExecutionOrder(78)]
public class HumanShield : MonoBehaviour
{
    public static Ped Held { get; private set; } public static bool Active => Held; public static bool Is(Ped p) => p && Held == p; public static int Blocked, Taken;
    static Game G => Game.I; Player P; Vector3 was, vel; float w;
    Transform uL, fL, hL; Ped armsOf; Transform puL, pfL, phL, puR, pfR, phR, neck;

    public static Ped Near(Player p)
    {
        Ped best = null; float bd = 1.9f; foreach (var o in Ped.all)
        {
            if (!o || !o.CanSeize) continue; var d = o.transform.position - p.transform.position; if (Mathf.Abs(d.y) > 1) continue; d.y = 0; float m = d.magnitude; if (m > bd) continue;
            if (m > .5f && Vector3.Dot(d / m, p.transform.forward) < .1f && Vector3.Dot(d / m, Flat(G.cam.transform.forward)) < .4f) continue;
            if (o.cop && Vector3.Dot(o.transform.forward, d) < 0) continue;      // an officer only from behind
            bd = m; best = o;
        }
        return best;
    }
    static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }
    public static void Key(Player p) { if (Active) { Let(true); return; } if (p.InCar || p.IsDown || p.Swimming || p.Climbing || G.busy) return; var o = Near(p); if (o) Take(p, o); }
    public static void Take(Player p, Ped o)
    {
        if (Active || !o.CanSeize) return; var s = p.GetComponent<HumanShield>(); if (!s) { s = p.gameObject.AddComponent<HumanShield>(); s.P = p; }
        o.Seize(); Held = o; Taken++; s.w = 0; s.was = p.transform.position; p.crouching = p.body.crouch = false; p.FreeHand(); Sfx.At(Sfx.Punch, o.transform.position, .5f, .8f, 20); G.Hostage(o); s.Follow(1);
    }
    // let go: shove = pushed away, otherwise they just sink to the ground
    public static void Let(bool shove)
    {
        var o = Held; Held = null; if (!o || o.st != Ped.State.Held) return; var f = G.player.transform.forward; o.Loose(shove ? f * 3.2f + Vector3.up * .7f : f * .6f); if (shove) Sfx.At(Sfx.Punch, o.transform.position, .6f, .7f, 20);
    }
    // a shot at the player: does the person in front catch it?
    public static bool Block(float dmg, Vector3 from)
    {
        if (!Active || Armor.inBlast) return false; var t = G.player.transform; var d = from - t.position; d.y = 0; if (d.sqrMagnitude < .6f || Vector3.Dot(t.forward, d.normalized) < .3f || Random.value > .9f) return false;
        var o = Held; var b = o.body.Bone("chest"); var at = b ? b.position : o.transform.position + Vector3.up * 1.2f; Fx.Blood(at, -d.normalized, 1, b); Sfx.At(Sfx.Flesh, at, .8f, Random.Range(.9f, 1.1f), 45); Blocked++; o.Shot(dmg, at, -d.normalized, b, false, false); return true;
    }

    void Update()
    {
        if (!Held) { Held = null; return; }
        if (Held.st != Ped.State.Held) { if (Held.Dead) G.hud.Toast("YOUR SHIELD IS DEAD", new Color(1, .5f, .45f)); Held = null; return; }
        if (!P || P.InCar || P.IsDown || P.Swimming || P.Climbing || G.busy || !P.body) { Let(false); return; }
        if (!G.menu && !G.paused) P.FreeHand(); if (Time.deltaTime > 0) Follow(Time.deltaTime);
    }
    void Follow(float dt)
    {
        var t = P.transform; var o = Held; var to = t.position + t.forward * .40f - t.right * .09f; to.y = t.position.y; var q = Quaternion.Euler(0, t.eulerAngles.y, 0); w = Mathf.MoveTowards(w, 1, dt * 4);
        o.transform.SetPositionAndRotation(Vector3.Lerp(o.transform.position, to, dt >= 1 ? .5f : w >= 1 ? 1 : Mathf.Min(1, dt * 14)), w >= 1 ? q : Quaternion.Slerp(o.transform.rotation, q, dt * 14));
        if (dt < 1) { var v = (t.position - was) / Mathf.Max(dt, 1e-4f); v.y = 0; if (v.magnitude > 8) v = Vector3.zero; vel = Vector3.Lerp(vel, v, Mathf.Min(1, dt * 12)); var lv = Quaternion.Inverse(q) * vel; o.body.Locomote(new Vector2(lv.x, lv.z)); }
        was = t.position;
    }
    // the left arm round the neck, both hands of the other one on that arm
    void LateUpdate()
    {
        if (!Held || !P || P.IsDown || P.InCar) return; var b = P.body.transform; if (!uL) { uL = HumanBody.Find(b, "upperarm.L"); fL = HumanBody.Find(b, "forearm.L"); hL = HumanBody.Find(b, "hand.L"); }
        if (armsOf != Held) { armsOf = Held; Transform F(string n) => HumanBody.Find(Held.body.transform, n); puL = F("upperarm.L"); pfL = F("forearm.L"); phL = F("hand.L"); puR = F("upperarm.R"); pfR = F("forearm.R"); phR = F("hand.R"); neck = F("neck"); if (!neck) neck = F("head"); }
        if (!uL || !fL || !hL || !neck) return; var f = Held.transform.forward; var r = Held.transform.right; var n = neck.position;
        Armed.IK(uL, fL, hL, n + f * .13f + r * .13f - Vector3.up * .05f, -r * .8f - Vector3.up * .5f + f * .5f, w);
        if (!puL || !puR) return; var grip = Vector3.Lerp(fL.position, hL.position, .62f) + f * .04f; var grip2 = Vector3.Lerp(fL.position, hL.position, .2f) + f * .05f;
        Armed.IK(puR, pfR, phR, grip, r * .9f - Vector3.up * .7f + f * .3f, w); Armed.IK(puL, pfL, phL, grip2, -r * .9f - Vector3.up * .7f + f * .3f, w);
    }
    void OnDisable() { if (Held) Let(false); }
}
