using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum GfxLevel { Low, Medium, High, Ultra }

// Graphics quality presets (pause menu: Esc, then click a level or press 1-4). Saved between sessions.
public static class Gfx
{
    public static GfxLevel Level { get; private set; } = GfxLevel.High;
    public static readonly string[] NAMES = { "LOW", "MEDIUM", "HIGH", "ULTRA" };
    public static readonly string[] DESC = {
        "Fastest. Lower resolution, short shadows, no ambient occlusion, smaller crowds and traffic.",
        "Balanced. Softer shadows, ambient occlusion, more people and cars.",
        "Full resolution, 4K shadows, detailed hair, busy streets. Recommended.",
        "Everything maxed: supersampling, longest view and shadow distance, sharpest reflections, biggest crowds."
    };
    public static int Q => (int)Level;
    public static int Peds => new[] { 35, 55, 80, 120 }[Q];
    public static int Traffic => new[] { 20, 30, 38, 55 }[Q];
    public static int Lamps => new[] { 16, 32, 48, 64 }[Q];
    public static float ProbeInterval => new[] { 1.6f, .9f, .6f, .35f }[Q];
    public static int ProbeSize => new[] { 128, 128, 256, 512 }[Q];
    public static bool HairCards => Level >= GfxLevel.High;

    public static bool testing;        // the automated test always starts on High and never touches the player's saved choice
    public static void Load() { Level = testing ? (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-low") >= 0 ? GfxLevel.Low : GfxLevel.High) : PlayerPrefs.HasKey("vegas.gfx") ? (GfxLevel)Mathf.Clamp(PlayerPrefs.GetInt("vegas.gfx"), 0, 3) : Guess(); Debug.Log($"[GFX] {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB graphics memory, {SystemInfo.systemMemorySize} MB memory, {SystemInfo.processorCount} threads"); }
    // First launch: pick a level this computer can run. Laptops with shared graphics start on Medium or Low.
    static GfxLevel Guess()
    {
        string n = SystemInfo.graphicsDeviceName.ToLowerInvariant(); int mem = SystemInfo.graphicsMemorySize; if (n.Contains("apple m")) return n.Contains("max") || n.Contains("ultra") ? GfxLevel.Ultra : GfxLevel.High;
        bool shared = n.Contains("intel") && !n.Contains("arc") || n.Contains("radeon(tm) graphics") || n.Contains("radeon graphics") || n.Contains("vega") && !n.Contains("56") && !n.Contains("64") || n.Contains("microsoft basic");
        if (shared) return n.Contains("xe") || n.Contains("iris") || n.Contains("780m") || n.Contains("680m") ? GfxLevel.Medium : GfxLevel.Low; return mem >= 7500 ? GfxLevel.High : mem >= 3500 ? GfxLevel.Medium : GfxLevel.Low;
    }
    public static void Set(GfxLevel l) { Level = l; if (!testing) { PlayerPrefs.SetInt("vegas.gfx", (int)l); PlayerPrefs.Save(); } Apply(); }

    public static void Apply()
    {
        var G = Game.I; int q = Q; IslandTiles.Quality();
        var rp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
        if (rp)
        {
            rp.renderScale = new[] { .72f, .88f, 1f, 1.2f }[q];
            rp.msaaSampleCount = new[] { 1, 2, 4, 4 }[q];
            rp.shadowDistance = new[] { 70f, 140f, 230f, 400f }[q];
            rp.shadowCascadeCount = new[] { 1, 2, 4, 4 }[q];
            rp.mainLightShadowmapResolution = new[] { 1024, 2048, 4096, 4096 }[q];
        }
        if (G.sun) G.sun.shadows = q == 0 ? LightShadows.Hard : LightShadows.Soft;
        QualitySettings.lodBias = new[] { .7f, 1.1f, 1.6f, 2.6f }[q];
        QualitySettings.globalTextureMipmapLimit = q == 0 ? 1 : 0;
        QualitySettings.anisotropicFiltering = q >= 2 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Enable;
        if (G.cam) G.cam.farClipPlane = new[] { 3500f, 8000f, 16000f, 30000f }[q];
        if (G.ssao) G.ssao.SetActive(q >= 1);
        var prof = G.volume ? G.volume.profile : null;
        if (prof)
        {
            if (prof.TryGet(out Bloom b)) b.highQualityFiltering.value = q >= 2;
            if (prof.TryGet(out MotionBlur mb)) { mb.active = q >= 2; mb.quality.value = q == 3 ? MotionBlurQuality.High : MotionBlurQuality.Medium; }
            if (prof.TryGet(out FilmGrain fg)) fg.active = q >= 2;
            if (prof.TryGet(out ChromaticAberration ca)) ca.active = q >= 1;
        }
        G.ApplyGfx(); HumanBody.ApplyGfxAll();
        Debug.Log($"[GFX] {NAMES[q]} renderScale={(rp ? rp.renderScale : 0)} shadows={(rp ? rp.shadowDistance : 0)}m");
    }
}
