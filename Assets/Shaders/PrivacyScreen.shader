// An ATM screen behind a privacy filter: micro-louvres let its light out only straight ahead. Seen from the front it is bright and
// readable; from the side it fades to black glass that mirrors the street (the reflection probes), with faint louvre bands as it goes.
Shader "Vegas/PrivacyScreen"
{
    Properties
    {
        _MainTex("Screen", 2D) = "black" {} _Glow("Brightness", Float) = 1.6 _Power("Privacy (higher: darker from the side)", Float) = 6
        _Tint("Glass", Color) = (.012, .014, .018, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Screen" Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex V
            #pragma fragment F
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST, _Tint; float _Glow, _Power;
            CBUFFER_END
            struct A { float3 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; };
            struct O { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float fog : TEXCOORD3; };
            O V(A a) { O o; o.ws = TransformObjectToWorld(a.p); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(a.n); o.uv = a.uv; o.fog = ComputeFogFactor(o.cs.z); return o; }
            half4 F(O i) : SV_Target
            {
                half3 n = normalize(i.n); half3 v = normalize(GetWorldSpaceViewDir(i.ws)); half nv = saturate(dot(n, v));
                half3 pic = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                // the louvres: brightness falls with the angle, the picture goes slightly blue-grey and banded before it is gone
                half k = pow(nv, _Power); half band = .82 + .18 * sin(i.uv.y * 760 + i.uv.x * 40);
                half3 screen = lerp(dot(pic, half3(.3, .5, .2)) * half3(.6, .7, .9), pic, k) * _Glow * k * lerp(band, 1, k * k);
                // the glass on top: dark, reflecting more of the street the flatter you look at it
                float2 suv = GetNormalizedScreenSpaceUV(i.cs); half3 r = reflect(-v, n); half3 env = GlossyEnvironmentReflection(r, i.ws, .06, 1, suv); half f = .04 + .96 * pow(1 - nv, 5);
                half3 c = _Tint.rgb + screen + env * f;
                c = MixFog(c, i.fog); return half4(c, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex V
            #pragma fragment F
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 V(float3 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            half F() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex V
            #pragma fragment F
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct O { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            O V(float3 p : POSITION, float3 n : NORMAL) { O o; o.cs = TransformObjectToHClip(p); o.n = TransformObjectToWorldNormal(n); return o; }
            half4 F(O i) : SV_Target { return half4(NormalizeNormalPerPixel(i.n), 0); }
            ENDHLSL
        }
    }
}
