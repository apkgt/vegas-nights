using UnityEngine;

// Sounds of the new weapons: recordings from Resources/Sfx (see Tools/gun_sounds.py), and existing ones played differently.
public static class XSfx
{
    static AudioClip[] zap; static AudioClip ray, flame, cold, coil, mini; static bool done;
    static void Load() { if (done) return; done = true; AudioClip L(string n) => Resources.Load<AudioClip>("Sfx/" + n); zap = new[] { L("zap_0"), L("zap_1"), L("zap_2") }; ray = L("ray_0"); flame = L("flame"); cold = L("cold"); coil = L("coil"); mini = L("minigun"); }
    public static AudioClip Zap { get { Load(); var c = zap[Random.Range(0, 3)]; return c ? c : Sfx.PlasmaHit; } } public static AudioClip BeamShot { get { Load(); return ray ? ray : Sfx.PlasmaHit; } } public static AudioClip FlameLoop { get { Load(); return flame ? flame : Sfx.FireLoop; } } public static AudioClip ColdLoop { get { Load(); return cold ? cold : Sfx.AirLoop; } } public static AudioClip ChargeLoop { get { Load(); return coil ? coil : Sfx.BeamLoop; } } public static AudioClip GunLoop { get { Load(); return mini ? mini : Sfx.ShotSmg; } }
    public static AudioClip Spinner => Sfx.EvPod ? Sfx.EvPod : Sfx.Rotor; public static AudioClip TideLoop => Sfx.BeamLoop ? Sfx.BeamLoop : Sfx.UfoLoop;
}
