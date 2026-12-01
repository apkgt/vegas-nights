using System;
using System.Reflection;
using UnityEngine;

// What a body can do has grown over time (jumping, swimming, blows on top of walking, getting in and out of cars as a motion). The other
// players' bodies use all of it when this version of the game has it, and do without where it does not: looked up once, by name.
public static class NetMoves
{
    delegate bool ActFn(HumanBody b, string clip, float rate, float fadeIn, float fadeOut, bool mirror, float start); delegate void DoorFn(HumanBody b, Car c, Vector3 seat, Vector3 p, Quaternion r, bool rear);
    static D Make<D>(Type t, string name, params Type[] args) where D : Delegate { try { var m = t?.GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly, null, args, null); return m == null ? null : (D)Delegate.CreateDelegate(typeof(D), m); } catch (Exception) { return null; } }
    static readonly Type B = typeof(HumanBody), F = typeof(float), O = typeof(bool), V = typeof(Vector3), doors = B.Assembly.GetType("Boarding"), styles = B.Assembly.GetType("MotionStyle");
    static readonly Action<HumanBody, bool, float> air = Make<Action<HumanBody, bool, float>>(B, "Air", O, F); static readonly Action<HumanBody, bool> launch = Make<Action<HumanBody, bool>>(B, "Launch", O), swim = Make<Action<HumanBody, bool>>(B, "set_Swim", O); static readonly Action<HumanBody, float> landed = Make<Action<HumanBody, float>>(B, "Landed", F); static readonly Action<HumanBody> moved = Make<Action<HumanBody>>(B, "Moved"); static readonly ActFn act = Make<ActFn>(B, "Act", typeof(string), F, F, F, O, F); static readonly Action<Armed> toss = Make<Action<Armed>>(typeof(Armed), "Toss"); static readonly FieldInfo mover = B.GetField("mover");
    static readonly Func<Car, Vector3, bool> worth = Make<Func<Car, Vector3, bool>>(doors, "Worth", typeof(Car), V); static readonly DoorFn goIn = Make<DoorFn>(doors, "In", B, typeof(Car), V, V, typeof(Quaternion), O), goOut = Make<DoorFn>(doors, "Out", B, typeof(Car), V, V, typeof(Quaternion), O); static readonly Action<HumanBody> stop = Make<Action<HumanBody>>(doors, "Stop", B); static readonly Func<HumanBody, bool> boards = Make<Func<HumanBody, bool>>(doors, "Active", B);
    // the new body: legs follow what the root really does
    public static bool New(HumanBody b) => b && mover != null && mover.GetValue(b) != null;
    public static void Air(HumanBody b, bool grounded, float vy) => air?.Invoke(b, grounded, vy); public static void Moved(HumanBody b) => moved?.Invoke(b); public static void Swim(HumanBody b, bool on) => swim?.Invoke(b, on);
    public static void Jump(HumanBody b, bool running) { if (New(b) && launch != null) launch(b, running); else Planted.On(b).Dip(0, .1f); } public static void Land(HumanBody b, float impact) { if (New(b) && landed != null) landed(b, impact); else Planted.On(b).Dip(.10f, .07f); }
    public static bool Act(HumanBody b, string clip) => New(b) && act != null && b.Has(clip) && act(b, clip, 1.2f, .06f, .20f, false, .05f);
    public static void Toss(Armed a) { if (toss != null) toss(a); else a.Punch(); }
    // the player's own way of moving, not somebody's from the street
    public static void Hero(HumanBody b) { try { if (styles == null) return; var s = styles.GetMethod("Player", new[] { O })?.Invoke(null, new object[] { b.female }); if (s != null) B.GetMethod("SetStyle", new[] { styles })?.Invoke(b, new[] { s }); } catch (Exception) { } }
    // through the door as a motion; false: nobody would see it, or it cannot be done: sit down at once
    public static bool In(HumanBody b, Car c, Vector3 seat, Vector3 p, Quaternion r, bool rear) { if (goIn == null || worth == null || !New(b) || !worth(c, p)) return false; goIn(b, c, seat, p, r, rear); return true; }
    public static bool Out(HumanBody b, Car c, Vector3 seat, Vector3 p, Quaternion r, bool rear) { if (goOut == null || worth == null || !New(b) || !worth(c, b.transform.position)) return false; goOut(b, c, seat, p, r, rear); return true; }
    public static bool AtDoor(HumanBody b) => boards != null && boards(b); public static void Stop(HumanBody b) => stop?.Invoke(b);
    // reading something on the phone (an arm pose that newer versions have)
    public static readonly BodyPose.P Read = Enum.TryParse("Text", out BodyPose.P p) ? p : BodyPose.P.None;
}
