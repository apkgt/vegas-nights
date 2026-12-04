using UnityEngine;

// Arms, legs and head for everything that has no animation of its own: the phone at the ear, filming, typing, a bag or a cup in the hand,
// hands up, waving, handing something over, and what two people do together: hugging, kissing, dancing, holding hands, going down on one knee, sitting down at a table.
// Hands reach for the other person's real bones, so nothing depends on how tall anybody is.
[DefaultExecutionOrder(55)]
public class BodyPose : MonoBehaviour
{
    public enum P { None, Call, Film, Hands, Wave, Give, Chat, Lean, Hug, Kiss, Hold, Dance, Kneel, Sit, Gasp, Clap, Cheer, Glass, Point, Text, Bag, Cup }
    HumanBody h; Transform hips, spine, chest, head, neck, uL, fL, hL, uR, fR, hR, tL, sL, oL, tR, sR, oR; P cur, next; float w, until, t; bool ok, legs; float sc = 1; GameObject phone, box, glass, bag, cup; static Material phoneM, screenM, velvet, gold, clear, cupM, lidM; static readonly Material[] bagM = new Material[4]; Vector3 fgR, plR, fgL, plL, swing, swingV, lastHand; bool axes; float sip, nextSip, seed; int bagC;
    public HumanBody with; public int part; public float seat = .46f; public Vector3 at;      // the other one; which half of the pose; how high the chair is; what they point at
    public static BodyPose On(HumanBody b) { var p = b.GetComponent<BodyPose>(); if (!p) { p = b.gameObject.AddComponent<BodyPose>(); p.Setup(b); } return p; }
    void Setup(HumanBody b)
    {
        h = b; Transform F(string n) => HumanBody.Find(b.transform, n); hips = F("hips"); spine = F("spine"); chest = F("chest"); head = F("head"); neck = F("neck"); uL = F("upperarm.L"); fL = F("forearm.L"); hL = F("hand.L"); uR = F("upperarm.R"); fR = F("forearm.R"); hR = F("hand.R"); tL = F("thigh.L"); sL = F("shin.L"); oL = F("foot.L"); tR = F("thigh.R"); sR = F("shin.R"); oR = F("foot.R");
        ok = spine && chest && head && neck && uL && fL && hL && uR && fR && hR; legs = hips && tL && sL && oL && tR && sR && oR; sc = b.hipHeight / .96f; b.layered = true; axes = b.HandAxes(true, out fgR, out plR) && b.HandAxes(false, out fgL, out plL); seed = Random.value * 10; bagC = Random.Range(0, 4); nextSip = Random.Range(2f, 6f);
    }
    // a glass bottle instead of a paper cup (Drinks); the player sips when they want to, not on a timer
    public int drinkKind = -1; public float sipRate = 1;      // which drink (Drinks.KINDS, -1 any soda); how fast they get through it
    public bool bottle, manualSip; public void Sip() { if (sip <= 0) sip = 2.2f; } public bool Sipping => sip > 0; public GameObject Held => cup; public void Drop() { cup = null; }
    public P Now => next; public float Weight => w; public Vector3 RightHand => hR ? hR.position : transform.position; public Vector3 LeftHand => hL ? hL.position : transform.position; public Vector3 Chest => chest ? chest.position : transform.position;
    public void Set(P p, float seconds = 0, HumanBody other = null, int half = 0) { if (next != p) t = 0; next = p; until = seconds > 0 ? Time.time + seconds : 0; if (other) with = other; if (p != P.None) part = half; enabled = true; }
    static void IK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole, float w)
    {
        float la = Vector3.Distance(a.position, b.position), lb = Vector3.Distance(b.position, c.position); var at = target - a.position; float d = Mathf.Clamp(at.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .004f); var dir = at.normalized; var pl = pole - Vector3.Dot(pole, dir) * dir; if (pl.sqrMagnitude < 1e-6f) pl = Vector3.down; pl.Normalize();
        float x = (la * la - lb * lb + d * d) / (2 * d), hh = Mathf.Sqrt(Mathf.Max(0, la * la - x * x)); var elbow = a.position + dir * x + pl * hh; a.rotation = Quaternion.Slerp(a.rotation, Quaternion.FromToRotation(b.position - a.position, elbow - a.position) * a.rotation, w); b.rotation = Quaternion.Slerp(b.rotation, Quaternion.FromToRotation(c.position - b.position, a.position + dir * d - b.position) * b.rotation, w);
    }
    void ArmR(Vector3 to, Vector3 pole, float k) => IK(uR, fR, hR, to, pole, k); void ArmL(Vector3 to, Vector3 pole, float k) => IK(uL, fL, hL, to, pole, k); void LegR(Vector3 to, Vector3 pole, float k) => IK(tR, sR, oR, to, pole, k); void LegL(Vector3 to, Vector3 pole, float k) => IK(tL, sL, oL, to, pole, k);
    // turns a hand: where the fingers point and where the palm looks
    void HandR(Vector3 fingers, Vector3 palm, float k) { if (axes) hR.rotation = Quaternion.Slerp(hR.rotation, Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(fgR, plR)), k); } void HandL(Vector3 fingers, Vector3 palm, float k) { if (axes) hL.rotation = Quaternion.Slerp(hL.rotation, Quaternion.LookRotation(fingers, palm) * Quaternion.Inverse(Quaternion.LookRotation(fgL, plL)), k); }
    void Nod(float a, Vector3 r) { neck.rotation = Quaternion.AngleAxis(a * .4f, r) * neck.rotation; head.rotation = Quaternion.AngleAxis(a * .6f, r) * head.rotation; }
    void Bend(float a, float b, Vector3 r) { spine.rotation = Quaternion.AngleAxis(a, r) * spine.rotation; chest.rotation = Quaternion.AngleAxis(b, r) * chest.rotation; }
    void Tilt(float a, Vector3 f) { neck.rotation = Quaternion.AngleAxis(a * .4f, f) * neck.rotation; head.rotation = Quaternion.AngleAxis(a * .6f, f) * head.rotation; }
    // the hips at this height (an absolute height: it must not add up while nobody looks and the animation sleeps)
    void Sink(float height, float k) { var p = hips.position; p.y = Mathf.Lerp(p.y, transform.position.y + height, k); hips.position = p; }

    // ------------------------------------------------------------------ things in their hands
    // on the way up the thing is in the hand, at the end it is where it belongs
    Vector3 InHand(Vector3 there) => axes ? Vector3.Lerp(hR.position + hR.rotation * fgR * (.075f * sc), there, Mathf.Clamp01(w * 3 - 2)) : there;
    void Phone(bool on, Vector3 pos, Quaternion rot)
    {
        if (!on) { if (phone && phone.activeSelf) phone.SetActive(false); return; }
        if (!phone)
        {
            if (!phoneM) { phoneM = Mats.Lit(new Color(.02f, .02f, .022f), .85f, .3f); screenM = Mats.Emissive(new Color(.02f, .03f, .04f), new Color(.35f, .55f, .8f), .9f); }
            phone = new GameObject("phone"); var a = new MB(); a.BoxC(Vector3.zero, new Vector3(.072f, .15f, .009f)); a.Build("case", phoneM, phone.transform, false); var s = new MB(); s.BoxC(new Vector3(0, 0, -.0052f), new Vector3(.064f, .138f, .001f)); s.Build("screen", screenM, phone.transform, false); Game.SetLayer(phone, Game.LPed);
        }
        phone.SetActive(true); phone.transform.SetPositionAndRotation(pos, rot);
    }
    void RingBox(bool on, Vector3 pos, Quaternion rot)
    {
        if (!on) { if (box && box.activeSelf) box.SetActive(false); return; }
        if (!box)
        {
            if (!velvet) { velvet = Mats.Lit(new Color(.16f, .02f, .05f), .12f); gold = Mats.Lit(new Color(1f, .78f, .3f), .9f, 1f); }
            box = new GameObject("ring box"); var a = new MB(); a.BoxC(Vector3.zero, new Vector3(.055f, .028f, .055f)); a.BoxR(new Vector3(0, .036f, -.032f), new Vector3(.055f, .05f, .012f), Quaternion.Euler(-12, 0, 0)); a.Build("box", velvet, box.transform, false); var g = new MB(); g.Ring(new Vector3(0, .024f, 0), Vector3.up, Vector3.right, .011f, .003f, 16); g.BoxR(new Vector3(0, .037f, 0), Vector3.one * .006f, Quaternion.Euler(45, 0, 45)); g.Build("ring", gold, box.transform, false); Game.SetLayer(box, Game.LPed);
        }
        box.SetActive(true); box.transform.SetPositionAndRotation(pos, rot);
    }
    void Drink(bool on, Vector3 pos, Quaternion rot)
    {
        if (!on) { if (glass && glass.activeSelf) glass.SetActive(false); return; }
        if (!glass) { if (!clear) clear = Mats.Glass(new Color(1f, .85f, .55f, .5f)); glass = new GameObject("glass"); var a = new MB(); a.Cyl(new Vector3(0, 0, 0), .026f, .004f, .006f, 12); a.Cyl(new Vector3(0, .004f, 0), .004f, .004f, .075f, 8); a.Cyl(new Vector3(0, .078f, 0), .012f, .03f, .08f, 14); a.Build("glass", clear, glass.transform, false); Game.SetLayer(glass, Game.LPed); }
        glass.SetActive(true); glass.transform.SetPositionAndRotation(pos, rot);
    }
    // a paper shopping bag that hangs from the hand and swings a little
    void Bag(bool on, Vector3 hand, Vector3 f)
    {
        if (!on) { if (bag && bag.activeSelf) bag.SetActive(false); return; }
        if (!bag)
        {
            if (!bagM[bagC]) bagM[bagC] = Mats.Lit(new[] { new Color(.62f, .46f, .30f), new Color(.10f, .10f, .11f), new Color(.75f, .73f, .68f), new Color(.50f, .10f, .16f) }[bagC], .18f); bag = new GameObject("bag"); var a = new MB(); a.BoxC(new Vector3(0, -.30f, 0), new Vector3(.11f, .30f, .26f)); foreach (float x in new[] { -.045f, .045f }) { a.BoxR(new Vector3(x, -.075f, -.055f), new Vector3(.008f, .165f, .008f), Quaternion.Euler(-30, 0, 0)); a.BoxR(new Vector3(x, -.075f, .055f), new Vector3(.008f, .165f, .008f), Quaternion.Euler(30, 0, 0)); } a.Build("bag", bagM[bagC], bag.transform, false); Game.SetLayer(bag, Game.LPed); bag.transform.localScale = Vector3.one * Mathf.Lerp(.8f, 1.1f, seed * .1f); lastHand = hand;
        }
        if (!bag.activeSelf) { bag.SetActive(true); lastHand = hand; swing = swingV = Vector3.zero; } float dt = Mathf.Min(Time.deltaTime, .05f); if (dt > 0) { var v = Vector3.ClampMagnitude((hand - lastHand) / dt, 4); lastHand = hand; var d = transform.InverseTransformDirection(v); swingV += (-swing * 55 - swingV * 4.5f + new Vector3(-d.x, 0, -d.z) * 16) * dt; swing += swingV * dt; swing = Vector3.ClampMagnitude(swing, 22); }
        bag.transform.SetPositionAndRotation(hand, Quaternion.LookRotation(f, Vector3.up) * Quaternion.Euler(swing.z, 0, -swing.x));
    }
    void Coffee(bool on, Vector3 pos, Quaternion rot)
    {
        if (!on) { if (cup && cup.activeSelf) cup.SetActive(false); return; }
        if (!cup && bottle) { cup = Drinks.Make(drinkKind >= 0 ? drinkKind : Random.Range(0, 4), h).gameObject; }
        if (!cup) { if (!cupM) { cupM = Mats.Lit(new Color(.80f, .77f, .70f), .25f); lidM = Mats.Lit(new Color(.10f, .08f, .07f), .4f); } cup = new GameObject("cup"); var a = new MB(); a.Cyl(Vector3.zero, .028f, .038f, .105f, 14); a.Build("cup", cupM, cup.transform, false); var b = new MB(); b.Cyl(new Vector3(0, .105f, 0), .040f, .034f, .012f, 14); b.Build("lid", lidM, cup.transform, false); Game.SetLayer(cup, Game.LPed); }
        cup.SetActive(true); cup.transform.SetPositionAndRotation(pos, rot);
    }
    void Empty(P keep) { if (keep != P.Bag) Bag(false, default, default); if (keep != P.Cup) Coffee(false, default, default); if (keep != P.Call && keep != P.Film && keep != P.Text) Phone(false, default, default); if (keep != P.Kneel) RingBox(false, default, default); if (keep != P.Glass && !(keep == P.Sit && part == 2)) Drink(false, default, default); }
    void OnDestroy() { if (phone) Destroy(phone); if (box) Destroy(box); if (glass) Destroy(glass); if (bag) Destroy(bag); if (cup) Destroy(cup); } void OnDisable() { Empty(P.None); }

    void LateUpdate()
    {
        if (!ok || !h.anim || !h.anim.enabled) { Empty(P.None); return; } float dt = Time.deltaTime; t += dt; if (until > 0 && Time.time > until) { until = 0; next = P.None; }
        if (cur != next) { w = Mathf.MoveTowards(w, 0, dt * 5); if (w <= 0 || cur == P.None) { cur = next; w = cur == P.None ? 0 : w; } } else w = Mathf.MoveTowards(w, cur == P.None ? 0 : 1, dt * 3.4f);
        if (w <= .001f) { Empty(P.None); if (cur == P.None && next == P.None) enabled = false; return; }
        float k = Mathf.SmoothStep(0, 1, w); Vector3 f = transform.forward, r = transform.right, u = Vector3.up, hp = head.position, me = transform.position; BodyPose o = null; if (with && cur >= P.Hug && cur <= P.Dance) { o = On(with); if (!o.ok) o = null; }
        switch (cur)
        {
            case P.Call: { float s = Mathf.Sin(t * 1.3f + seed) * .012f; head.rotation = Quaternion.AngleAxis(-9 * k, f) * head.rotation; hp = head.position; ArmR(hp + (r * .118f + f * (.085f + s) - u * .060f) * sc, -u * 1.2f + r * .55f + f * .55f, k); HandR((u * .90f - f * .34f - r * .05f).normalized, (-r * .95f - f * .2f).normalized, k * .9f); Phone(w > .2f, InHand(hp + (r * .098f + f * .040f + u * .052f) * sc), Quaternion.LookRotation(r, (u * .9f - f * .42f).normalized)); break; }
            case P.Film: { var a = hp + (f * .40f - u * .02f) * sc; ArmR(a + (r * .10f - u * .03f) * sc, r * .6f - u, k); ArmL(a + (-r * .10f - u * .03f) * sc, -r * .6f - u, k); Phone(w > .2f, (hR.position + hL.position) * .5f + (f * .03f + u * .03f) * sc, Quaternion.LookRotation(f, r)); break; }
            case P.Hands: ArmR(hp + (r * .30f + u * .13f + f * .12f) * sc, r - u * .4f - f * .2f, k); ArmL(hp + (-r * .30f + u * .13f + f * .12f) * sc, -r - u * .4f - f * .2f, k); HandR((u + r * .12f).normalized, (f + r * .1f).normalized, k * .85f); HandL((u - r * .12f).normalized, (f - r * .1f).normalized, k * .85f); break;
            case P.Wave: if (h.mover != null) { if (next == P.Wave && !h.Gesturing && !h.Acting) h.Gesture("Wave", 1, .3f); break; } ArmR(hp + (r * (.30f + Mathf.Sin(t * 10) * .07f) + u * .12f + f * .12f) * sc, r * .8f - u, k); break;
            case P.Give: ArmR(chest.position + (f * .46f + r * .10f - u * .04f) * sc, -u + r * .4f, k); break;
            case P.Chat: if (h.mover != null) { if (next == P.Chat) h.Talk(.35f); break; } { float s = Mathf.Sin(t * 3.1f), s2 = Mathf.Sin(t * 4.3f + 1); ArmR(chest.position + (f * (.30f + s * .04f) + r * (.20f + s2 * .05f) - u * (.20f - s * .05f)) * sc, -u + r * .7f, k * .8f); neck.rotation = Quaternion.AngleAxis(s2 * 3 * k, r) * neck.rotation; break; }
            case P.Lean: Bend(5 * k, 5 * k, r); head.rotation = Quaternion.AngleAxis((h.female ? -9 : 11) * k, f) * head.rotation; ArmR(chest.position + (f * .30f + r * .12f - u * .05f) * sc, -u + r, k * .8f); ArmL(chest.position + (f * .30f - r * .12f - u * .12f) * sc, -u - r, k * .8f); break;
            // one arm over the shoulder, one under; the heads pass each other on the left
            case P.Hug: if (!o) break; { Bend(4 * k, 4 * k, r); var c = o.chest.position; float s = Mathf.Sin(t * 2.2f) * .02f; ArmR(c + (f * .11f + r * .05f + u * (.15f + s)) * sc, r + u * .3f, k); ArmL(c + (f * .11f - r * .07f - u * (.11f - s)) * sc, -r - u * .4f, k); Tilt(17 * k, f); break; }
            // part 0: hands on the waist; part 1: arms round the neck
            case P.Kiss: if (!o) break; { Bend(4.5f * k, 4.5f * k, r); if (part == 0 && o.hips) { var c = o.hips.position; ArmR(c + (f * .06f + r * .14f + u * .13f) * sc, r - u * .3f, k); ArmL(c + (f * .06f - r * .14f + u * .13f) * sc, -r - u * .3f, k); } else { var c = o.neck.position; ArmR(c + (f * .05f + r * .085f - u * .01f) * sc, r - u * .5f, k); ArmL(c + (f * .05f - r * .085f - u * .01f) * sc, -r - u * .5f, k); } Tilt(-11 * k, f); break; }
            // hand in hand: both reach for the point between them, the arms swing with the steps
            case P.Hold: if (!o) break; { var op = with.transform.position; var m = (me + op) * .5f; m.y = Mathf.Min(me.y, op.y) + .80f * Mathf.Min(sc, o.sc); m += f * (Mathf.Sin(Time.time * 4.8f) * .06f * Mathf.Clamp01(h.GaitSpeed / 1.4f)); float far = Mathf.Clamp01((1.3f - Vector3.Distance(new Vector3(me.x, 0, me.z), new Vector3(op.x, 0, op.z))) * 4); if (Vector3.Dot(op - me, r) > 0) ArmR(m, -f * .7f + r * .3f, k * far); else ArmL(m, -f * .7f - r * .3f, k * far); break; }
            // part 0 leads: a hand on the other's back; part 1: a hand on the leader's shoulder; the other two hands meet at the side
            // the weight goes from one foot to the other, the free heel lifts; alone: the dance clips
            case P.Dance: if (!o) { if (!with && h.mover != null && next == P.Dance && !h.Acting) h.Act(Random.value < .5f ? "Dance1" : "Dance2", 1, .4f, .45f, Random.value < .5f); break; } { float s = Mathf.Sin(Time.time * 1.9f), sw = Mathf.Sin(Time.time * 1.9f + .35f) * (part == 0 ? 1 : -1); if (legs) { Vector3 fl = oL.position, fr = oR.position; Quaternion ql = oL.rotation, qr = oR.rotation; float lift = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Abs(sw) * 1.5f - .45f)) * k; hips.position += (r * (sw * .040f) - u * (.006f + .008f * Mathf.Abs(sw))) * (k * sc); hips.rotation = Quaternion.AngleAxis(sw * 3.5f * k, f) * hips.rotation; spine.rotation = Quaternion.AngleAxis(-sw * 3.5f * k, f) * spine.rotation; LegL(fl + u * (sw > 0 ? lift * .035f : 0) * sc, f - r * .1f, k); LegR(fr + u * (sw < 0 ? lift * .035f : 0) * sc, f + r * .1f, k); oL.rotation = Quaternion.AngleAxis(sw > 0 ? lift * 14 : 0, r) * ql; oR.rotation = Quaternion.AngleAxis(sw < 0 ? lift * 14 : 0, r) * qr; } var m = (me + with.transform.position) * .5f; m.y = me.y + 1.26f * (sc + o.sc) * .5f; spine.rotation = Quaternion.AngleAxis((part == 0 ? 3 : -3) * s * k, f) * spine.rotation; var c = o.chest.position; if (part == 0) { ArmR(c + (f * .10f + r * .10f - u * .17f) * sc, r - u * .4f, k); ArmL(m - r * .40f * sc, -r * .4f - u, k); } else { ArmL(c + (-r * .17f + u * .15f + f * .02f) * sc, -r - u * .4f, k); ArmR(m + r * .40f * sc, r * .4f - u, k); } break; }
            case P.Kneel: if (!legs) break; Sink(.53f * sc, k); LegL(me + (f * .36f - r * .10f + u * .085f) * sc, f * .75f + u * .5f, k); LegR(me + (-f * .38f + r * .10f + u * .10f) * sc, f * .75f - u * .66f, k); ArmL(me + (f * .36f - r * .12f + u * .54f) * sc, -r - u * .2f, k * .8f); ArmR(chest.position + (f * .40f + r * .04f + u * .10f) * sc, -u + r * .4f, k); RingBox(w > .5f, hR.position + (f * .09f + u * .035f) * sc, Quaternion.LookRotation(f, u)); break;
            // part 0: hands on the knees; part 1: at a table; part 2: at a table, raising a glass
            case P.Sit: if (!legs) break; { float s = Mathf.Sin(t * 1.7f + sc * 40) * .02f; Sink(seat + .075f, k); LegL(me + (f * .38f - r * .11f + u * .085f) * sc, f + u * .4f, k); LegR(me + (f * .38f + r * .11f + u * .085f) * sc, f + u * .4f, k); if (part == 0) { ArmR(me + (f * .27f + r * .13f) * sc + u * (seat + .17f), r - f * .3f, k); ArmL(me + (f * .27f - r * .13f) * sc + u * (seat + .17f), -r - f * .3f, k); } else { if (part == 2) { ArmR(chest.position + (f * .38f + r * .08f + u * (.10f + s)) * sc, -u + r * .5f, k); Drink(w > .4f, hR.position + (f * .05f - u * .06f) * sc, Quaternion.identity); } else ArmR(me + (f * (.43f + s) + r * .16f) * sc + u * (.80f + s), r - u * .6f, k); ArmL(me + (f * (.43f - s) - r * .16f) * sc + u * .79f, -r - u * .6f, k); } break; }
            case P.Gasp: ArmR(hp + (f * .135f + r * .055f - u * .115f) * sc, r * .35f - u * 1.5f + f * .5f, k); ArmL(hp + (f * .135f - r * .055f - u * .115f) * sc, -r * .35f - u * 1.5f + f * .5f, k); HandR((u * .8f - r * .55f).normalized, (-f * .9f - u * .2f).normalized, k * .8f); HandL((u * .8f + r * .55f).normalized, (-f * .9f - u * .2f).normalized, k * .8f); Nod(5 * k, r); break;
            case P.Clap: { float s = Mathf.Abs(Mathf.Sin(t * 8)); ArmR(chest.position + (f * .27f + r * (.045f + .085f * s) + u * .00f) * sc, r - u, k); ArmL(chest.position + (f * .27f - r * (.045f + .085f * s) + u * .00f) * sc, -r - u, k); HandR((f * .75f + u * .6f - r * .12f).normalized, -r, k * .85f); HandL((f * .75f + u * .6f + r * .12f).normalized, r, k * .85f); break; }
            case P.Cheer: { float s = Mathf.Sin(t * 7); ArmR(hp + (r * (.26f + s * .05f) + u * (.30f + s * .05f) + f * .06f) * sc, r - f * .2f, k); ArmL(hp + (-r * (.26f - s * .05f) + u * (.30f - s * .05f) + f * .06f) * sc, -r - f * .2f, k); break; }
            case P.Glass: ArmR(chest.position + (f * .36f + r * .10f + u * .12f) * sc, -u + r * .5f, k); HandR((f * .80f - r * .55f + u * .15f).normalized, (-r * .75f - f * .6f).normalized, k * .8f); Drink(w > .4f, axes ? hR.position + (hR.rotation * fgR * .080f + hR.rotation * plR * .030f) * sc - u * .10f * sc : hR.position + (f * .05f - u * .06f) * sc, Quaternion.identity); break;
            // typing while walking or waiting: head down, thumb at work, the other hand helps when standing
            case P.Text: { float s = Mathf.Sin(t * 9 + seed) * .004f, stand = Mathf.Clamp01(1 - h.GaitSpeed * 1.5f); Nod(20 * k, r); Bend(2 * k, 3 * k, r); var a = chest.position + (f * .33f - u * .02f + r * .02f) * sc; ArmR(a + (r * .055f - u * (.055f + s) - f * .02f) * sc, r * .55f - u - f * .2f, k); HandR((f * .55f + u * .72f - r * .30f).normalized, (-f * .55f + u * .55f - r * .5f).normalized, k * .85f); if (stand > .01f) { ArmL(a + (-r * .055f - u * .060f - f * .02f) * sc, -r * .55f - u - f * .2f, k * stand); HandL((f * .55f + u * .72f + r * .30f).normalized, (-f * .55f + u * .55f + r * .5f).normalized, k * stand * .85f); } if (axes) { Vector3 fg = hR.rotation * fgR, pl = hR.rotation * plR; Phone(w > .2f, hR.position + (fg * .108f + pl * .022f) * sc, Quaternion.LookRotation(-pl, fg)); } break; }
            case P.Bag: { var sh = uR.position; float s = Mathf.Sin(Time.time * 5f + seed) * .03f * Mathf.Clamp01(h.GaitSpeed); ArmR(sh + (-u * .545f + r * .075f + f * (.03f + s)) * sc, r * .4f - f, k * .8f); HandR((-u * .97f + f * .2f).normalized, -r, k * .6f); Bag(w > .3f, hR.position + (-u * .075f + f * .01f) * sc, f); break; }
            case P.Cup: { if (t > nextSip && sip <= 0 && !manualSip) { sip = 2.2f; nextSip = t + Random.Range(6f, 13f); } if (sip > 0) sip -= dt; float q = sip > 0 ? Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(sip, 2.2f - sip) * 1.9f)) : 0; var rest = chest.position + (f * .27f + r * .17f - u * .20f) * sc; var lips = head.position + (f * .165f + r * .055f - u * .055f) * sc; ArmR(Vector3.Lerp(rest, lips, q), r * Mathf.Lerp(.35f, .8f, q) - u, k); HandR((f * .80f - r * .62f + u * .1f).normalized, (-r * .75f - f * .6f).normalized, k * .85f); Nod((bottle ? -16 : -9) * q * k, r); Coffee(w > .35f, hR.position + (hR.rotation * fgR * .078f + hR.rotation * plR * .046f) * sc - u * (bottle ? .1f : .052f) + u * (bottle ? .06f * q : 0), Quaternion.AngleAxis((bottle ? -112 : -38) * q, r)); if (bottle && cup) { var bt = cup.GetComponent<Bottle>(); if (bt) { bt.Drinking(q, dt); if (bt.Empty && sip <= 0 && !manualSip) { Drinks.Toss(bt, f * 2.5f + u * 2f + r * 1.5f); cup = null; Set(P.None); } } } break; }
            case P.Point: { var d = (at - uR.position).normalized; ArmR(uR.position + d * .54f * sc, -u + r * .3f, k); HandR(d, (-u - r * .3f).normalized, k * .85f); break; }
        }
        Empty(cur);
    }
}
