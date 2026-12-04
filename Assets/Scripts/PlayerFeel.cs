using System.Collections;
using UnityEngine;

// The body against the street: a punch or a kick that finds no person finds a car and dents it, standing and walking on a car
// dents the bonnet and roof under your feet (landing on it from a jump dents it more), and the air a big truck pushes ahead of it
// shoves you about.
public partial class Player
{
    Vector3 gust; float stompDist, stompFall; bool stompAir; Car stompCar;
    public Vector3 GustNow => gust;
    // wind and similar: a push that fades out over a second, on top of whatever you are doing
    public void Gust(Vector3 dv) { if (InCar || rag || !cc || !cc.enabled) return; gust += dv; if (gust.sqrMagnitude > 64) gust = gust.normalized * 8; }

    IEnumerator CarBlow(float wait, float k, bool kick)
    {
        yield return new WaitForSeconds(wait); if (InCar || IsDown || !cc) yield break;
        var f = transform.forward; var o = transform.position + Vector3.up * (kick ? .55f : 1.2f) - f * .25f;
        if (!Physics.SphereCast(o, .16f, f, out var h, 1.25f, 1 << Game.LCar, QueryTriggerInteraction.Ignore)) yield break;
        var c = h.collider.GetComponentInParent<Car>(); if (!c || !c.dmg) yield break;
        c.dmg.Dent(h.point, (f - h.normal).normalized, (kick ? 1.6f : 1f) * k);
        Feel.Thud(h.point, kick ? 1.2f : .8f); Feel.CarHits++;
        if (c.rb && !c.rb.isKinematic) c.rb.AddForceAtPosition(f * (kick ? 420 : 260) * k, h.point, ForceMode.Impulse);
        Game.I.rig.Kick(kick ? .9f : .5f); BodyLife.Exert(body, kick ? .05f : .035f);
    }

    // after the walking code: what the car under you, and the air around you, do to you
    public void FeelTick(float dt)
    {
        if (InCar || rag || !cc || !cc.enabled || dt <= 0) { gust = Vector3.zero; stompCar = null; stompAir = false; return; }
        if (gust.sqrMagnitude > .0004f) { cc.Move(gust * dt + (grounded ? Vector3.down * .02f : Vector3.zero)); gust = Vector3.MoveTowards(gust, Vector3.zero, (grounded ? 4.5f : 1.5f) * dt); }
        // a jump right next to a car: high enough to get onto it
        if (!grounded && vel.y > 4.5f && vel.y < 6f && !stompAir) { var nc = CarTop.Beside(transform.position, transform.forward, out float top); if (nc && top - transform.position.y > .55f && top - transform.position.y < 1.7f) Launch(Vector3.up * Mathf.Sqrt(2 * 20 * (top - transform.position.y + .35f))); }
        if (!grounded) { stompAir = true; stompFall = Mathf.Min(stompFall, vel.y); return; }
        var c = CarTop.Under(transform.position, out var at);
        if (!c) { stompCar = null; stompAir = false; stompFall = 0; return; }
        if (stompAir) { float k = Mathf.Clamp01((-stompFall - 1.5f) / 9f); c.dmg.Dent(at, Vector3.down, .7f + k * 2.6f); Feel.Thud(at, .5f + k); Feel.Stomps++; stompAir = false; stompFall = 0; }
        if (c != stompCar) { stompCar = c; stompDist = 0; }
        stompDist += Speed * dt; if (stompDist > .62f) { stompDist = 0; c.dmg.Dent(at, Vector3.down, Speed > 4.5f ? .7f : .4f); Feel.Creak(at); Feel.Stomps++; }
    }
}
