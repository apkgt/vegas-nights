using System.Collections;
using UnityEngine;

// A hard frontal crash at speed: whoever sits in front is thrown out through the windshield.
public static class CrashOut
{
    public const float FAST = 17f, HARD = 13f; public static int Count; public static float LastSpeed; static bool soon;

    // n: contact normal (points into this car), vn: closing speed along it that this car has to take
    public static void Check(Car c, Vector3 v, Vector3 n, float vn)
    {
        var G = Game.I; if (soon || !G || !G.started || G.busy || G.autoDrive || c.tracked || c.dead) return; var p = G.player; if (!p || p.car != c) return; var bd = Boarding.Of(p.body); if (bd && bd.Entering) return;
        float ahead = Vector3.Dot(v, c.transform.forward); if (ahead < FAST || vn < HARD || Vector3.Dot(n, c.transform.forward) > -.5f) return;
        if (p.Passenger && c.seat && p.body.transform.localPosition.z < c.seat.localPosition.z - .5f) return;      // the back seat holds you
        soon = true; G.StartCoroutine(Go(c, p, v));
    }
    static IEnumerator Go(Car c, Player p, Vector3 v)
    {
        yield return new WaitForFixedUpdate(); soon = false; if (!c || !p || p.car != c || Game.I.busy) yield break;
        Count++; LastSpeed = v.magnitude; p.ThrownOut(c, v);
    }
    // the body starts inside the car's collision box: the two leave each other alone until it is clear
    public static IEnumerator Clear(Car c, Ragdoll r, float most)
    {
        var a = r.GetComponentsInChildren<Collider>(); var b = c.GetComponentsInChildren<Collider>(); Set(true); float t = 0;
        // overlaps at the start may push the body apart from things, but not fling it: no more than a few metres up
        var rbs = r.GetComponentsInChildren<Rigidbody>(); foreach (var x in rbs) { x.maxDepenetrationVelocity = 2.5f; if (!x.isKinematic) x.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic; }
        for (float k = 0; k < .9f; k += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); if (!c || !r) yield break; foreach (var x in rbs) if (x && !x.isKinematic) { var u = x.linearVelocity; if (u.y > 6) { u.y = 6; x.linearVelocity = u; } if (u.magnitude > most) x.linearVelocity = u.normalized * most; } }
        while (t < 9)
        {
            t += .15f; yield return new WaitForSeconds(.15f); if (!c || !r) yield break; if (t < .5f) continue; bool near = false;
            foreach (var x in a) if (x && x.enabled && !x.isTrigger) foreach (var y in b) if (y && y.enabled && !y.isTrigger && x.bounds.Intersects(y.bounds)) near = true;
            if (!near) break;
        }
        Set(false);
        void Set(bool on) { foreach (var x in a) if (x && !x.isTrigger) foreach (var y in b) if (y && !y.isTrigger) Physics.IgnoreCollision(x, y, on); }
    }
}
