// A body that turns to ash: charcoal with a glowing edge that eats it away (_Amount 0..1).
Shader "Vegas/Ash"
{
    Properties { _Amount ("Amount", Range(0, 1.2)) = 0 [HDR] _Edge ("Edge", Color) = (6, 2, 0.5, 1) _Char ("Char", Color) = (0.06, 0.055, 0.05, 1) _Scale ("Scale", Float) = 11 }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Edge, _Char; float _Amount, _Scale;
            CBUFFER_END
            struct A { float4 p : POSITION; float3 n : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 rs : TEXCOORD2; float fog : TEXCOORD3; };

            float hash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise (float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y); }
            float hash3 (float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float noise3 (float3 x) { float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z); }

            float left (float3 rs) { float3 p = rs * _Scale; float n = noise3(p) * 0.55 + noise3(p * 2.9 + 3) * 0.3 + noise3(p * 8) * 0.15; return saturate(n * 1.15 - 0.05 + saturate(1.4 - rs.y) * 0.12) - _Amount; }
            V vert (A v) { V o; o.ws = TransformObjectToWorld(v.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(v.n); o.rs = o.ws - TransformObjectToWorld(float3(0, 0, 0)); o.fog = ComputeFogFactor(o.cs.z); return o; }
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode" = "UniversalForward" } ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            half4 frag (V i) : SV_Target
            {
                float k = left(i.rs); clip(k); float3 nn = normalize(i.n); Light L = GetMainLight(); float nl = saturate(dot(nn, L.direction) * 0.6 + 0.4); float crack = noise3(i.rs * _Scale * 4.5); float3 col = _Char.rgb * (L.color * nl + SampleSH(nn)) * (0.6 + crack);
                float edge = pow(saturate(1 - k / 0.16), 2.2); col += _Edge.rgb * edge + _Edge.rgb * pow(saturate(1 - abs(crack - 0.5) * 7), 3) * 0.5 * saturate(_Amount * 3); return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode" = "DepthOnly" } ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half frag (V i) : SV_Target { clip(left(i.rs)); return i.cs.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode" = "DepthNormals" } ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (V i) : SV_Target { clip(left(i.rs)); return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
