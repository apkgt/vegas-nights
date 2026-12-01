// Fountain jet: a column of torn, rising water. Soft at the edges, streaky inside, fraying towards the top; lit by the sky
// and sun by day and by warm lamps at its foot at night. Used on a unit-height tapered cylinder scaled to the jet's height.
Shader "Vegas/Jet"
{
    Properties { _Lamp ("Lamp colour at night", Color) = (1, 0.93, 0.8, 1) }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Lamp;
            CBUFFER_END
            float4 _SkyParams;     // y = night
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 os : TEXCOORD2; float fog : TEXCOORD3; float seed : TEXCOORD4; };
            float hash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise (float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y); }
            V vert (A v)
            {
                V o; float3 base = TransformObjectToWorld(float3(0, 0, 0));
                float3 ws = TransformObjectToWorld(v.p.xyz); float h = ws.y - base.y;
                o.seed = frac(base.x * 0.37 + base.z * 0.71) * 50;
                float t = _Time.y; float sway = (noise(float2(h * 0.13 - t * 1.3, o.seed)) - 0.5) * h * 0.05;
                ws.xz += float2(sway, sway * 0.6);
                o.ws = ws; o.cs = TransformWorldToHClip(ws); o.n = normalize(v.n * float3(1, 0.05, 1)); o.os = v.p.xyz; o.fog = ComputeFogFactor(o.cs.z); return o;
            }
            half4 frag (V i) : SV_Target
            {
                float3 V3 = GetWorldSpaceNormalizeViewDir(i.ws); float edge = saturate(abs(dot(normalize(i.n), V3)) * 1.15);
                float a = atan2(i.os.x, i.os.z) * 2.2 + i.seed, y = i.ws.y, t = _Time.y, top = saturate(i.os.y);
                float n = noise(float2(a * 2.0, y * 0.22 - t * 4.5)) * 0.55 + noise(float2(a * 5.0, y * 0.8 - t * 9.0)) * 0.3 + noise(float2(a * 11.0, y * 2.4 - t * 15.0)) * 0.15;
                float alpha = saturate(n * 1.9 - 0.25 - top * 0.35) * pow(edge, 1.3) * (1 - smoothstep(0.82, 1.0, top)) * 0.8;
                Light L = GetMainLight(); float night = _SkyParams.y;
                half3 lit = L.color * (0.35 + 0.65 * pow(saturate(dot(-V3, L.direction) * 0.5 + 0.5), 2)) * 0.55 + SampleSH(float3(0, 1, 0)) * 0.9;
                lit += _Lamp.rgb * night * 0.62 * (0.35 + 0.65 * exp(-(1 - saturate(1 - top)) * 1.6));
                half3 col = MixFog(lit, i.fog);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
