using UnityEngine;

// Standing still means standing still: while the idle clip plays the feet stay where they are and the hips only sway a little. Also bends
// the knees (Dip) for the take-off and the landing of a jump.
[DefaultExecutionOrder(48)]
public class Planted : MonoBehaviour
{
    struct Rest { public bool ok; public Quaternion fl, fr; public float ankle; public Vector3 hips; } static readonly Rest[] rests = new Rest[5];
    HumanBody h; Transform hips, tL, sL, oL, tR, sR, oR; float w, dip, dipTo, dipRate; Rest rest; float sc = 1; public float Dipped => dip; public float Weight => w;
    public static Planted On(HumanBody b) { var p = b.GetComponent<Planted>(); if (!p) { p = b.gameObject.AddComponent<Planted>(); p.Setup(b); } return p; }
    void Setup(HumanBody b)
    {
        h = b; Transform F(string n) => HumanBody.Find(transform, n); hips = F("hips"); tL = F("thigh.L"); sL = F("shin.L"); oL = F("foot.L"); tR = F("thigh.R"); sR = F("shin.R"); oR = F("foot.R"); if (!hips || !oL || !oR || b.alien) { enabled = false; return; }
        sc = Mathf.Max(.5f, b.BodyScale); int v = Mathf.Clamp(b.variant, 0, 3); if (!rests[v].ok) rests[v] = Measure(); rest = rests[v]; if (!rest.ok) enabled = false;
    }
    // looks through the idle clip once: how high the ankles are, how flat feet are turned, where the hips are on average
    Rest Measure()
    {
        var q = new Rest { ankle = 9 }; int n = 24; float ll = 9, lr = 9; for (int i = 0; i < n; i++) { if (!h.SampleIdle(i / (float)n)) return default; var l = transform.InverseTransformPoint(oL.position); var r = transform.InverseTransformPoint(oR.position); q.hips += transform.InverseTransformPoint(hips.position) / n; if (l.y < ll) { ll = l.y; q.fl = Quaternion.Inverse(transform.rotation) * oL.rotation; } if (r.y < lr) { lr = r.y; q.fr = Quaternion.Inverse(transform.rotation) * oR.rotation; } q.ankle = Mathf.Min(q.ankle, Mathf.Min(l.y, r.y)); }
        q.ankle /= sc; q.hips /= sc; q.ok = true; return q;
    }
    public void Dip(float amount, float time) { dipTo = amount; dipRate = Mathf.Max(.2f, Mathf.Abs(amount - dip) / Mathf.Max(.02f, time)); }
    static void Leg(Transform a, Transform b, Transform c, Vector3 to, Vector3 knee, float k)
    {
        Vector3 A = a.position, B = b.position, C = c.position, T = Vector3.Lerp(C, to, k); float l1 = Vector3.Distance(A, B), l2 = Vector3.Distance(B, C), d = Mathf.Clamp(Vector3.Distance(A, T), Mathf.Abs(l1 - l2) + .01f, l1 + l2 - .002f); var dir = (T - A).normalized; float x = (l1 * l1 - l2 * l2 + d * d) / (2 * d), y = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - x * x)); var pole = Vector3.ProjectOnPlane(Vector3.Lerp((B - A).normalized, knee, .75f), dir).normalized; var nb = A + dir * x + pole * y;
        a.rotation = Quaternion.FromToRotation(B - A, nb - A) * a.rotation; b.rotation = Quaternion.FromToRotation(c.position - b.position, A + dir * d - b.position) * b.rotation;
    }
    void LateUpdate()
    {
        float dt = Time.deltaTime; if (dt <= 0) return; dip = Mathf.MoveTowards(dip, dipTo, dipRate * dt); var cam = Game.I ? Game.I.cam : null; bool near = cam && (cam.transform.position - transform.position).sqrMagnitude < 24 * 24; bool idle = h.Current == "Idle" && near && !h.crouch; w = Mathf.MoveTowards(w, idle ? 1 : 0, dt * (idle ? 4.5f : 8)); if (w <= .001f && dip < .002f || !near) return;
        var f = transform.forward; var r = transform.right; Vector3 pl = oL.position, pr = oR.position; Quaternion ql = oL.rotation, qr = oR.rotation; float s = sc;
        if (w > 0)
        {
            var lh = transform.InverseTransformPoint(hips.position); var m = rest.hips * s; var want = new Vector3((lh.x - m.x) * .20f, lh.y, (lh.z - m.z) * .4f); hips.position = transform.TransformPoint(Vector3.Lerp(lh, want, w)); float gy = transform.position.y + rest.ankle * s;
            var gl = transform.position - r * .098f * s + f * .018f * s; gl.y = gy; var gr = transform.position + r * .098f * s - f * .022f * s; gr.y = gy; pl = Vector3.Lerp(pl, gl, w); pr = Vector3.Lerp(pr, gr, w); ql = Quaternion.Slerp(ql, transform.rotation * Quaternion.Euler(0, -7, 0) * rest.fl, w); qr = Quaternion.Slerp(qr, transform.rotation * Quaternion.Euler(0, 7, 0) * rest.fr, w);
        }
        if (dip > .001f) hips.position += Vector3.down * dip * s; Leg(tL, sL, oL, pl, f - r * .12f, 1); Leg(tR, sR, oR, pr, f + r * .12f, 1); oL.rotation = ql; oR.rotation = qr;
    }
}
