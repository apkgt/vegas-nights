// Ice over whatever is already drawn (an extra material on the same mesh): hoarfrost that grows with _Amount, lit by sun and sky.
Shader "Vegas/Frost"
{
    Properties { _Amount ("Amount", Range(0, 1)) = 0 _Tint ("Tint", Color) = (0.80, 0.92, 1, 1) _Scale ("Scale", Float) = 9 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-60" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Back Offset -1, -1
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint; float _Amount, _Scale;
            CBUFFER_END
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 rs : TEXCOORD2; float fog : TEXCOORD3; };

            float hash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise (float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y); }
            float hash3 (float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float noise3 (float3 x) { float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z); }

            V vert (A v) { V o; o.ws = TransformObjectToWorld(v.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(v.n); o.rs = o.ws - TransformObjectToWorld(float3(0, 0, 0)); o.fog = ComputeFogFactor(o.cs.z); return o; }
            half4 frag (V i) : SV_Target
            {
                float3 p = i.rs * _Scale; float n = noise3(p) * 0.5 + noise3(p * 2.7 + 5) * 0.3 + noise3(p * 7.1) * 0.2; float3 nn = normalize(i.n);
                float grow = smoothstep(1 - _Amount * 1.25 - 0.12, 1 - _Amount * 1.25 + 0.14, n * 0.85 + nn.y * 0.1 + 0.05); if (grow <= 0.003) discard;
                float3 bump = float3(noise3(p * 5.3), noise3(p * 5.3 + 17), noise3(p * 5.3 + 31)) - 0.5; nn = normalize(nn + bump * 0.7); float3 view = GetWorldSpaceNormalizeViewDir(i.ws);
                Light L = GetMainLight(); float nl = saturate(dot(nn, L.direction) * 0.7 + 0.3); float3 hv = normalize(L.direction + view); float spec = pow(saturate(dot(nn, hv)), 60) * 1.6; float rim = pow(1 - saturate(dot(nn, view)), 2.5);
                float spark = pow(saturate(noise3(p * 19) * 1.25 - 0.22), 18) * 3; float3 col = _Tint.rgb * (L.color * nl * 0.75 + SampleSH(nn) * 0.9) * (0.75 + 0.35 * n); col += L.color * (spec + spark * nl) + _Tint.rgb * rim * 0.35;
                return half4(MixFog(col, i.fog), grow * lerp(0.62, 0.93, n));
            }
            ENDHLSL
        }
    }
}
