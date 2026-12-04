using UnityEngine;

// The newer parts of the street (bodies, marks, footprints, puddles, trucks, planes, moods, details) started and ticked in one
// place. Each runs on its own: if one of them throws, it is reported once and the others carry on.
public static class Living
{
    static readonly System.Collections.Generic.HashSet<string> told = new System.Collections.Generic.HashSet<string>();
    static void Run(string n, System.Action a) { try { a(); } catch (System.Exception x) { if (told.Add(n + x.Message)) Debug.LogError($"[LIVING] {n}: {x}"); } }
    public static void Init()
    {
        Run("feel", Feel.Init); Run("body", BodyLife.Init); Run("marks", BodyMarks.Init); Run("feet", Feet.Init); Run("airport", Airport.Init); Run("moods", StreetMoods.Init); Run("details", Details.Init);
    }
    public static void Tick(float dt)
    {
        var G = Game.I; if (!G) return;
        Run("feel", () => Feel.Tick(dt)); Run("semis", () => Semis.Tick(dt)); Run("body", () => BodyLife.Tick(dt)); Run("marks", () => BodyMarks.Tick(dt)); Run("feet", () => Feet.Tick(dt));
        Run("drinks", () => Drinks.Tick(dt)); Run("airport", () => Airport.Tick(dt)); Run("moods", () => StreetMoods.Tick(dt)); Run("details", () => Details.Tick(dt));
    }
}
