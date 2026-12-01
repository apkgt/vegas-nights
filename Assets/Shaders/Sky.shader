// Physically based sky for Vegas Nights (URP skybox). The colour of the air comes from a small look-up texture that
// Hidden/Vegas/SkyLut fills by ray-marching Rayleigh, Mie and ozone through the atmosphere (see Sky.cs); this shader
// adds the sun disc, the moon, a few faint stars, thin drifting clouds and the city's light dome at night.
Shader "Vegas/Sky"
{
    Properties
    {
        _Lut ("Sky radiance LUT", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Lut); SAMPLER(sampler_Lut);
            float4 _SkySun;        // xyz direction to the sun
            float4 _SkyMoon;       // xyz direction to the moon, w brightness
            float4 _SkySunCol;     // sun disc radiance (after the atmosphere)
            float4 _SkyCloudLit, _SkyCloudShade;   // cloud colour on the sunny and shaded side
            float4 _SkyParams;     // x cloud cover, y night 0..1, z time, w brightness
            float4 _SkyGlow;       // city light dome colour
            float4 _SkyCity;       // xz direction towards the Strip, w strength

            struct A { float4 p : POSITION; };
            struct V { float4 cs : SV_POSITION; float3 d : TEXCOORD0; };
            V vert (A v) { V o; o.cs = TransformObjectToHClip(v.p.xyz); o.d = v.p.xyz; return o; }

            float hash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }
            float fbm (float2 p, int n)
            {
                float a = 0.5, s = 0;
                [loop] for (int k = 0; k < n; k++) { s += a * noise(p); p = mul(float2x2(1.6, 1.2, -1.2, 1.6), p) + 7.3; a *= 0.5; }
                return s;
            }
            float3 hash3 (float3 p) { p = frac(p * float3(443.897, 441.423, 437.195)); p += dot(p, p.yzx + 19.19); return frac((p.xxy + p.yxx) * p.zyx); }

            half4 frag (V i) : SV_Target
            {
                float3 d = normalize(i.d), s = _SkySun.xyz;
                // LUT: u = azimuth from the sun (0..1 = 0..180 deg), v = elevation, square-root spaced around the horizon
                float el = asin(clamp(d.y, -1, 1)), v = 0.5 + 0.5 * sign(el) * sqrt(abs(el) / 1.5707963);
                float2 dh = normalize(d.xz + 1e-5), sh = normalize(s.xz + 1e-5);
                float u = acos(clamp(dot(dh, sh), -1, 1)) / 3.14159265;
                float3 col = SAMPLE_TEXTURE2D_LOD(_Lut, sampler_Lut, float2(u, v), 0).rgb;
                float above = saturate(d.y * 40 + 0.5);

                // sun disc with limb darkening and a soft aureole
                float c = dot(d, s), ang = acos(clamp(c, -1, 1));
                float disc = smoothstep(0.0052, 0.0044, ang) * (0.55 + 0.45 * sqrt(saturate(1 - ang * ang / (0.0049 * 0.0049))));
                col += _SkySunCol.rgb * (disc * 30.0 + exp(-ang * 42) * 0.5) * above;

                // night: the moon, and only the brightest stars (this is Las Vegas)
                float night = _SkyParams.y;
                if (night > 0.02)
                {
                    float mc = acos(clamp(dot(d, _SkyMoon.xyz), -1, 1));
                    float md = smoothstep(0.0062, 0.0052, mc);
                    float3 mr = normalize(cross(_SkyMoon.xyz, float3(0, 1, 0.01))), mu = cross(mr, _SkyMoon.xyz);
                    float2 mp = float2(dot(d, mr), dot(d, mu)) * 190;
                    float sea = 0.72 + 0.28 * noise(mp * 2.2 + 3);
                    col += _SkyMoon.w * (md * sea * float3(1.0, 0.97, 0.9) + exp(-mc * 30) * 0.02) * above;
                    float3 cell = d * 90, id = floor(cell); float3 h = hash3(id);
                    float3 st = (id + 0.2 + 0.6 * h) / 90; float dist = length(cross(d, normalize(st)));
                    float bright = step(0.965, h.z) * pow(h.x, 3.0);
                    float tw = 0.75 + 0.25 * sin(_SkyParams.z * (2 + 3 * h.y) + h.x * 40);
                    col += night * bright * tw * exp(-dist * dist * 2.2e6) * 0.5 * smoothstep(0.08, 0.5, d.y) * lerp(float3(1, 0.85, 0.7), float3(0.8, 0.88, 1), h.y);
                    // light dome over the city: warm near the horizon, a little stronger towards the Strip
                    float dome = exp(-max(0, d.y) * 5.5) * (0.65 + 0.35 * dot(dh, _SkyCity.xz) * _SkyCity.w);
                    col += _SkyGlow.rgb * dome * night;
                }

                // thin clouds on a plane far above, fading into the haze near the horizon
                float cover = _SkyParams.x;
                if (d.y > 0.015 && cover > 0.01)
                {
                    float2 p = d.xz / (d.y + 0.09) * 0.75 + _SkyParams.z * float2(0.0021, 0.0008);
                    float w = fbm(p * 0.7 + 4, 3);
                    float n = fbm(float2(p.x * 1.15 + w * 1.6, p.y * 2.3 + w), 5);
                    float n2 = fbm(p * 3.1 + w * 2, 3);
                    float cl = smoothstep(1.02 - cover, 1.32 - cover, n + n2 * 0.28);
                    cl *= smoothstep(0.02, 0.22, d.y) * 0.85;
                    float lit = 0.45 + 0.55 * saturate(0.5 + 0.5 * c) + pow(saturate(c), 24) * 1.2;
                    float3 cc = lerp(_SkyCloudShade.rgb, _SkyCloudLit.rgb, saturate(lit * (1.15 - 0.5 * cl)));
                    cc += _SkyGlow.rgb * night * 0.6;
                    col = lerp(col, cc, cl);
                }
                return half4(max(col, 0) * _SkyParams.w, 1);
            }
            ENDHLSL
        }
    }
}
