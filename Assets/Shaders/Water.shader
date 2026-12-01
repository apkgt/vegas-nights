// Water for lakes, ponds and pools (URP).
// - three scrolling layers of ripple normals
// - Fresnel blend between the reflection probe (sky, buildings, city lights at night) and the water body
// - the water body is lit along the refracted view ray down to a virtual floor _Depth metres below the surface,
//   absorbing light with distance, so flat polygons read as deep water; pools get tiles, grout and caustics there
// - sharp sun glints with main-light shadows, scene fog
Shader "Vegas/Water"
{
    Properties
    {
        _DeepColor ("Deep water colour", Color) = (0.02, 0.09, 0.1, 1)
        _TileColor ("Floor colour", Color) = (0.55, 0.8, 0.9, 1)
        _Tiles ("Pool tiles (0 = natural floor)", Float) = 0
        _Depth ("Virtual depth (m)", Float) = 3
        _Absorb ("Absorption per metre", Float) = 0.55
        _NormalTex ("Ripple normals", 2D) = "bump" {}
        _WaveScale ("Ripple size (m)", Float) = 7
        _WaveSpeed ("Ripple speed", Float) = 0.6
        _WaveStrength ("Ripple strength", Float) = 0.5
        _Roughness ("Reflection roughness", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _DeepColor, _TileColor;
            float _Tiles, _Depth, _Absorb, _WaveScale, _WaveSpeed, _WaveStrength, _Roughness;
            float4 _NormalTex_ST;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CityRay.hlsl"

            TEXTURE2D(_NormalTex); SAMPLER(sampler_NormalTex);

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float2 Ripple (float2 uv)
            {
                float2 n = SAMPLE_TEXTURE2D(_NormalTex, sampler_NormalTex, uv).rg * 2.0 - 1.0;
                return n;
            }

            float Caustics (float2 p, float t)
            {
                float2 q = p * 1.6; float c = 0;
                [unroll] for (int k = 0; k < 3; k++)
                {
                    q += float2(sin(q.y * 1.3 + t * 1.1), cos(q.x * 1.1 - t * 0.9)) * 0.65;
                    c += abs(sin(q.x) * sin(q.y));
                }
                return pow(saturate(1.0 - c * 0.42), 3.0);
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 P = i.positionWS;
                float t = _Time.y * _WaveSpeed;
                float2 uv = P.xz / _WaveScale;
                float2 d = Ripple(uv + float2(0.031, 0.019) * t)
                         + Ripple(uv * 0.41 + float2(-0.017, 0.026) * t) * 1.3
                         + Ripple(uv * 2.7 + float2(0.012, -0.043) * t) * 0.45;
                float3 N = normalize(float3(d.x * _WaveStrength, 1.0, d.y * _WaveStrength));
                float3 V = GetWorldSpaceNormalizeViewDir(P);
                float NdotV = saturate(dot(N, V));
                float F = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);

                float4 sc = TransformWorldToShadowCoord(P);
                Light L = GetMainLight(sc);
                float shadow = L.shadowAttenuation;

                // reflection: sky, buildings and lights from the reflection probe
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                half3 refl = GlossyEnvironmentReflection(R, P, _Roughness, 1.0, GetNormalizedScreenSpaceUV(i.positionCS)); if (_CityRayOn.x > .5) { half4 cr = SAMPLE_TEXTURE2D_LOD(_CityRayTex, sampler_CityRayTex, GetNormalizedScreenSpaceUV(i.positionCS) + (N.xz * .02), _Roughness * 4); refl = lerp(refl, cr.rgb / max(cr.a, .05), saturate(cr.a)); }      // the live probe, like every other material

                // water body along the refracted ray down to a virtual floor
                float3 rd = refract(-V, N, 1.0 / 1.33);
                float travel = _Depth / max(0.06, -rd.y);
                float3 floorP = P + rd * travel;
                half3 sky = SampleSH(float3(0, 1, 0));
                half3 lightIn = L.color * saturate(L.direction.y) * (0.35 + 0.65 * shadow) + sky;
                half3 floorCol = _TileColor.rgb;
                if (_Tiles > 0.5)
                {
                    float2 g = abs(frac(floorP.xz / 0.32) - 0.5);
                    float grout = smoothstep(0.43, 0.48, max(g.x, g.y));
                    floorCol *= lerp(1.0, 0.72, grout);
                    floorCol *= 0.8 + 0.9 * Caustics(floorP.xz, _Time.y) * shadow * saturate(L.direction.y * 2.0);
                }
                float transmit = exp(-travel * _Absorb);
                half3 body = lerp(_DeepColor.rgb, floorCol, transmit) * lightIn;
                // light scattered inside the water (brighter where the surface faces the sun)
                body += _DeepColor.rgb * L.color * shadow * saturate(dot(N, L.direction)) * 0.35;

                // sun glints
                float3 H = normalize(L.direction + V);
                float nh = saturate(dot(N, H));
                half3 glint = L.color * shadow * (pow(nh, 1400.0) * 90.0 + pow(nh, 160.0) * 1.2);

                half3 col = lerp(body, refl, F) + glint;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vertD
            #pragma fragment fragD
            struct A { float4 positionOS : POSITION; };
            float4 vertD (A v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half fragD () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vertN
            #pragma fragment fragN
            struct A { float4 positionOS : POSITION; };
            float4 vertN (A v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half4 fragN () : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
