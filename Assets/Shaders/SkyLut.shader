// Fills the sky look-up texture: single scattering of sunlight by air (Rayleigh), dust (Mie) and absorption by ozone,
// plus a cheap isotropic multiple-scattering term so twilight stays blue instead of going black. Units: the sun's
// irradiance is 1, the game multiplies by its sun strength. u = azimuth from the sun (0..180 deg), v = elevation with
// square-root spacing around the horizon. Below the horizon the lit ground (seen through the haze) is returned.
Shader "Hidden/Vegas/SkyLut"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            float _SunElev, _Haze, _Strength; float4 _Ground;
            static const float RG = 6360e3, RT = 6420e3, HR = 8000, HM = 1200;
            static const float3 BR = float3(5.802e-6, 13.558e-6, 33.1e-6), BO = float3(0.650e-6, 1.881e-6, 0.085e-6);

            float2 hit (float3 o, float3 d, float r) { float b = dot(o, d), c = dot(o, o) - r * r, h = b * b - c; if (h < 0) return float2(-1, -1); h = sqrt(h); return float2(-b - h, -b + h); }
            float3 density (float h) { return float3(exp(-h / HR), exp(-h / HM), max(0, 1 - abs(h - 25000) / 15000)); }
            float3 sunTrans (float3 p, float3 s)
            {
                float2 g = hit(p, s, RG); float t = hit(p, s, RT).y;
                float3 od = 0; float ds = t / 10;
                [loop] for (int k = 0; k < 10; k++) { float h = length(p + s * ds * (k + 0.5)) - RG; od += density(max(0, h)) * ds; }
                float3 tr = exp(-(BR * od.x + 4.4e-6 * _Haze * od.y + BO * od.z));
                // soft planet shadow instead of a hard terminator
                float mu = dot(normalize(p), s), hor = -sqrt(max(0, 1 - (RG / length(p)) * (RG / length(p))));
                return tr * smoothstep(hor - 0.02, hor + 0.02, mu);
            }
            float4 frag (v2f_img i) : SV_Target
            {
                float az = i.uv.x * UNITY_PI, e = i.uv.y * 2 - 1; e = sign(e) * e * e * UNITY_PI * 0.5;
                float3 d = float3(cos(e) * cos(az), sin(e), cos(e) * sin(az)), s = float3(cos(_SunElev), sin(_SunElev), 0);
                float3 o = float3(0, RG + 620, 0);                       // Las Vegas is 620 m above the sea
                float tmax = hit(o, d, RT).y; float2 g = hit(o, d, RG); bool ground = g.x > 0; if (ground) tmax = g.x;
                const int N = 28; float3 od = 0, col = 0, ms = 0; float prev = 0;
                float c = dot(d, s), pr = 3.0 / (16 * UNITY_PI) * (1 + c * c), gg = 0.78;
                float pm = 3.0 / (8 * UNITY_PI) * ((1 - gg * gg) * (1 + c * c)) / ((2 + gg * gg) * pow(1 + gg * gg - 2 * gg * c, 1.5));
                [loop] for (int k = 0; k < N; k++)
                {
                    float f = (k + 1.0) / N, t = tmax * f * f, dt = t - prev; float3 p = o + d * (prev + dt * 0.5); prev = t;
                    float h = max(0, length(p) - RG); float3 den = density(h); od += den * dt;
                    float3 tr = exp(-(BR * od.x + 4.4e-6 * _Haze * od.y + BO * od.z)) * dt, st = sunTrans(p, s);
                    float3 sr = BR * den.x, sm = 4.0e-6 * _Haze * den.y;
                    col += tr * st * (sr * pr + sm * pm);
                    // light that has already bounced: proportional to what reaches this height, bluer and nearly uniform
                    float day = smoothstep(-0.20, 0.16, s.y);
                    ms += tr * (sr + sm) * (st * 0.5 + day * float3(0.055, 0.082, 0.132)) / (4 * UNITY_PI) * 0.9;
                }
                col += ms;
                if (ground)
                {
                    float3 gp = o + d * tmax, n = normalize(gp); float3 tr = exp(-(BR * od.x + 4.4e-6 * _Haze * od.y + BO * od.z));
                    col += tr * _Ground.rgb / UNITY_PI * (sunTrans(gp + n * 10, s) * saturate(dot(n, s)) + smoothstep(-0.14, 0.3, s.y) * float3(0.07, 0.09, 0.12));
                }
                return float4(col * _Strength, 1);
            }
            ENDCG
        }
    }
}
