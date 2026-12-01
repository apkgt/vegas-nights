using UnityEngine;

// Physically based sky and daylight. The sun's colour is what is left of white sunlight after it has crossed the air at
// its current height; the sky comes from a look-up texture ray-marched on the GPU (SkyLut.shader, drawn by Sky.shader);
// ambient light and haze colour are sampled from the same model on the CPU. So noon, golden hour, dusk and night all
// follow from the sun's position, and everything that mirrors or is lit by the sky stays in step with it.
public static class Sky
{
    const float RG = 6360e3f, RT = 6420e3f, HR = 8000f, HM = 1200f, Haze = 1.25f;
    public const float SunL = 2.4f;                                   // strength of the sun above the atmosphere (URP light units)
    const float SkyGain = 1.22f;                                       // photographs show the sky a little brighter than single scattering gives
    static readonly Vector3 BR = new Vector3(5.802e-6f, 13.558e-6f, 33.1e-6f), BO = new Vector3(0.650e-6f, 1.881e-6f, 0.085e-6f);
    static Material lutMat, skyMat; static RenderTexture lut; static float lastElev = 999, cover = .33f;
    public static Vector3 sun, up, horizon, ground, equator;           // linear radiance: direct sun, sky seen from above, haze, lit ground, sides

    public static void Init(Game G)
    {
        lutMat = new Material(G.mSkyLut); skyMat = new Material(G.mSky);
        lut = new RenderTexture(256, 128, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "SkyLut" };
        lut.Create(); skyMat.SetTexture("_Lut", lut); RenderSettings.skybox = skyMat; lastElev = 999;
        cover = Random.Range(.22f, .42f);
    }

    static Vector3 Mul(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
    static Vector3 Exp(Vector3 a) => new Vector3(Mathf.Exp(-a.x), Mathf.Exp(-a.y), Mathf.Exp(-a.z));
    // The real sky loses a factor of ten thousand between sunset and night; a game's lamps and signs cannot follow that, so the
    // sky is lifted as the sun sinks (the same thing a camera's longer exposure does to a blue-hour photograph).
    static readonly (float e, float g)[] LIFT = { (-14, 60), (-10, 46), (-7, 24), (-4, 10.5f), (-2, 5.2f), (0, 2.9f), (3, 1.75f), (8, 1.15f), (14, 1) };
    static float Lift(float e)
    {
        if (e <= LIFT[0].e) return LIFT[0].g;
        for (int i = 1; i < LIFT.Length; i++) if (e <= LIFT[i].e) { float t = (e - LIFT[i - 1].e) / (LIFT[i].e - LIFT[i - 1].e); return Mathf.Exp(Mathf.Lerp(Mathf.Log(LIFT[i - 1].g), Mathf.Log(LIFT[i].g), t)); }
        return 1;
    }
    static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    static Vector3 Density(float h) => new Vector3(Mathf.Exp(-h / HR), Mathf.Exp(-h / HM), Mathf.Max(0, 1 - Mathf.Abs(h - 25000) / 15000));
    static Vector3 Extinction(Vector3 od) => BR * od.x + Vector3.one * (4.4e-6f * Haze * od.y) + BO * od.z;
    static bool Hit(Vector3 o, Vector3 d, float r, out float t0, out float t1)
    {
        float b = Vector3.Dot(o, d), c = o.sqrMagnitude - r * r, h = b * b - c; t0 = t1 = -1; if (h < 0) return false;
        h = Mathf.Sqrt(h); t0 = -b - h; t1 = -b + h; return true;
    }
    static Vector3 SunTrans(Vector3 p, Vector3 s, int n)
    {
        Hit(p, s, RT, out _, out float t); Vector3 od = Vector3.zero; float ds = t / n;
        for (int k = 0; k < n; k++) { float h = (p + s * (ds * (k + .5f))).magnitude - RG; od += Density(Mathf.Max(0, h)) * ds; }
        float m = p.magnitude, mu = Vector3.Dot(p, s) / m, hor = -Mathf.Sqrt(Mathf.Max(0, 1 - (RG / m) * (RG / m)));
        return Exp(Extinction(od)) * Smooth(hor - .02f, hor + .02f, mu);
    }
    // Radiance of the clear sky in direction d for a sun of irradiance 1 (same maths as SkyLut.shader).
    static Vector3 Radiance(Vector3 d, Vector3 s)
    {
        var o = new Vector3(0, RG + 620, 0); Hit(o, d, RT, out _, out float tmax);
        const int N = 18; Vector3 od = Vector3.zero, col = Vector3.zero, ms = Vector3.zero; float prev = 0;
        float c = Vector3.Dot(d, s), pr = 3f / (16 * Mathf.PI) * (1 + c * c), g = .78f;
        float pm = 3f / (8 * Mathf.PI) * ((1 - g * g) * (1 + c * c)) / ((2 + g * g) * Mathf.Pow(1 + g * g - 2 * g * c, 1.5f));
        float day = Smooth(-.20f, .16f, s.y);
        for (int k = 0; k < N; k++)
        {
            float f = (k + 1f) / N, t = tmax * f * f, dt = t - prev; var p = o + d * (prev + dt * .5f); prev = t;
            var den = Density(Mathf.Max(0, p.magnitude - RG)); od += den * dt;
            Vector3 tr = Exp(Extinction(od)) * dt, st = SunTrans(p, s, 6), sr = BR * den.x, sm = Vector3.one * (4.0e-6f * Haze * den.y);
            col += Mul(Mul(tr, st), sr * pr + sm * pm);
            ms += Mul(Mul(tr, sr + sm), st * .5f + new Vector3(.055f, .082f, .132f) * day) * (.9f / (4 * Mathf.PI));
        }
        return col + ms;
    }

    static Color Gamma(Vector3 v) => new Color(v.x, v.y, v.z, 1).gamma;

    // Everything that depends on the sun's height: called every frame, the costly part only when the sun has moved.
    public static void Tick(Game G, Vector3 sd, float elev, float night, Light sunLight)
    {
        if (Mathf.Abs(elev - lastElev) > .08f)
        {
            lastElev = elev;
            var s = new Vector3(Mathf.Cos(elev * Mathf.Deg2Rad), Mathf.Sin(elev * Mathf.Deg2Rad), 0);
            lutMat.SetFloat("_SunElev", elev * Mathf.Deg2Rad); lutMat.SetFloat("_Haze", Haze); lutMat.SetFloat("_Strength", Mathf.PI * SunL * SkyGain * Lift(elev));
            lutMat.SetVector("_Ground", new Vector4(.36f, .31f, .25f, 1)); Graphics.Blit(null, lut, lutMat);
            float E0 = Mathf.PI * SunL * SkyGain * Lift(elev);
            Vector3 Dir(float el, float az) { el *= Mathf.Deg2Rad; az *= Mathf.Deg2Rad; return new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az)); }
            Vector3 zen = Radiance(Vector3.up, s), mid = Vector3.zero, low = Vector3.zero;
            foreach (float az in new[] { 25f, 90f, 155f }) { mid += Radiance(Dir(35, az), s) / 3; low += Radiance(Dir(7, az), s) / 3; }
            sun = SunTrans(new Vector3(0, RG + 630, 0), s, 16) * SunL;
            up = (zen * .35f + mid * .45f + low * .2f) * E0; horizon = (low * .7f + mid * .3f) * E0;
            ground = Mul(new Vector3(.30f, .26f, .21f), sun * Mathf.Max(0, s.y) + up);
            equator = horizon * .55f + ground * .45f;
        }
        // direct light
        float m = Mathf.Max(sun.x, Mathf.Max(sun.y, sun.z));
        if (m > 1e-4f) sunLight.color = Gamma(sun / m);
        // never exactly 0: URP would promote the moon to main light
        sunLight.intensity = Mathf.Max(.003f, m);
        // what is left after dark: skyglow of a bright city, warm near the ground
        Vector3 nUp = new Vector3(.0200f, .0190f, .0260f) * night, nEq = new Vector3(.0380f, .0300f, .0265f) * night, nGr = new Vector3(.0200f, .0150f, .0110f) * night;
        RenderSettings.ambientSkyColor = Gamma(up + nUp); RenderSettings.ambientEquatorColor = Gamma(equator + nEq); RenderSettings.ambientGroundColor = Gamma(ground * .9f + nGr);
        RenderSettings.fogColor = Gamma(horizon * .92f + new Vector3(.016f, .0128f, .0120f) * night);
        // sky shader
        Shader.SetGlobalVector("_SkySun", sd); Shader.SetGlobalVector("_SkyMoon", new Vector4(-sd.x, -sd.y, -sd.z, 1.1f * night));
        Shader.SetGlobalVector("_SkySunCol", sun);
        Shader.SetGlobalVector("_SkyCloudLit", sun * .42f + up * .9f + new Vector3(.012f, .010f, .010f) * night); Shader.SetGlobalVector("_SkyCloudShade", up * .8f + horizon * .22f + new Vector3(.006f, .005f, .006f) * night);
        Shader.SetGlobalVector("_SkyParams", new Vector4(cover, night, Time.time, 1f));
        Shader.SetGlobalVector("_SkyGlow", new Vector4(.075f, .054f, .042f, 0));
        var to = new Vector3(-400, 0, -1200) - (G.cam ? G.cam.transform.position : Vector3.zero); to.y = 0; float dist = to.magnitude; if (dist > 1) to /= dist;
        Shader.SetGlobalVector("_SkyCity", new Vector4(to.x, 0, to.z, Mathf.Clamp01(dist / 2500f)));
    }

    // Camera exposure (stops) by sun height: the eye and the camera open up as it gets dark, but not all the way.
    static readonly (float e, float ev)[] EV = { (-14, 1.0f), (-8, 1.05f), (-4, 1.1f), (-1, 1.1f), (3, .85f), (10, .4f), (20, .1f), (32, -.05f) };
    public static float Exposure(float elev)
    {
        if (elev <= EV[0].e) return EV[0].ev;
        for (int i = 1; i < EV.Length; i++) if (elev <= EV[i].e) return Mathf.Lerp(EV[i - 1].ev, EV[i].ev, (elev - EV[i - 1].e) / (EV[i].e - EV[i - 1].e));
        return 0;
    }
}
