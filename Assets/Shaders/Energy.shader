// Beams, rings, pulses and columns of light for the weapons that should not exist. Additive. _Mode: 0 beam (line), 1 disc of swirling
// light round a hole, 2 shell of a pulse, 3 column from the sky, 4 flat shock ring, 5 the black ball itself (drawn over what is behind it).
Shader "Vegas/Energy"
{
    Properties
    {
        [HDR] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Mode ("Mode", Float) = 0
        _Speed ("Speed", Float) = 4
        _Len ("Length", Float) = 1
        _Core ("Core", Float) = 1
        _Noise ("Noise", Float) = 0.6
        [HideInInspector] _Src ("src", Float) = 1
        [HideInInspector] _Dst ("dst", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+30" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend [_Src] [_Dst] ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; float _Mode, _Speed, _Len, _Core, _Noise, _Src, _Dst;
            CBUFFER_END
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; half4 c : TEXCOORD3; float3 os : TEXCOORD4; };

            float hash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise (float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y); }
            float hash3 (float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float noise3 (float3 x) { float3 i = floor(x), f = frac(x); f = f * f * (3 - 2 * f); return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z); }

            V vert (A v)
            {
                V o; o.ws = TransformObjectToWorld(v.p.xyz); o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(v.n); o.uv = v.uv; o.c = v.c; o.os = v.p.xyz; return o;
            }
            half4 frag (V i) : SV_Target
            {
                float t = _Time.y * _Speed; float3 col = 0; float3 view = GetWorldSpaceNormalizeViewDir(i.ws); float3 nn = normalize(i.n + 1e-5);
                float2 suv = GetNormalizedScreenSpaceUV(i.cs); float eye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams), mine = i.cs.w; float soft = saturate((eye - mine) / 0.35);
                if (_Mode < 0.5)
                {
                    float y = abs(i.uv.y * 2 - 1); float u = i.uv.x * _Len;
                    float n = noise(float2(u * 1.6 - t, i.uv.y * 3 + t * 0.3)) * 0.6 + noise(float2(u * 5 - t * 2.3, i.uv.y * 7)) * 0.4; float w = lerp(1, 0.5 + 1.0 * n, _Noise);
                    float core = pow(saturate(1 - y / max(0.05, 0.40 * w)), 1.5), glow = pow(saturate(1 - y), 2.2) * (0.35 + 0.65 * n);
                    col = lerp(_Color.rgb, (_Color.r + _Color.g + _Color.b) * 0.45 + 0.4, core * 0.8) * core * 2.4 * _Core + _Color.rgb * glow;
                }
                else if (_Mode < 1.5)
                {
                    float2 q = i.uv * 2 - 1; float r = length(q); float s = sin(t * 0.6 + 2.4 / max(r, 0.2)), c = cos(t * 0.6 + 2.4 / max(r, 0.2)); float2 p = float2(q.x * c - q.y * s, q.x * s + q.y * c);
                    float n = noise(p * 5 + 3) * 0.55 + noise(p * 13) * 0.3 + noise(p * 29) * 0.15; float band = smoothstep(0.26, 0.36, r) * smoothstep(1.0, 0.42, r);
                    float hot = smoothstep(0.62, 0.30, r); col = lerp(_Color.rgb, float3(1, 0.92, 0.85) * 1.6, hot * 0.7) * band * (0.25 + 1.6 * n * n) * 1.8; col += _Color.rgb * pow(saturate(1 - abs(r - 0.33) * 14), 2) * 2.2;
                }
                else if (_Mode < 2.5)
                {
                    float f = pow(1 - saturate(abs(dot(nn, view))), 2.0); float n = noise3(i.ws * 1.4 + t) * 0.6 + noise3(i.ws * 4.1 - t * 1.7) * 0.4; float arc = pow(saturate(1 - abs(n - 0.5) * 9), 3);
                    col = _Color.rgb * (f * 1.5 + 0.05 + arc * _Noise * 1.4);
                }
                else if (_Mode < 3.5)
                {
                    float3 vx = normalize(float3(view.x, 0, view.z)), nx = normalize(float3(nn.x, 0, nn.z) + 1e-5); float e = pow(abs(dot(nx, vx)), 2.6); float a = atan2(i.os.x, i.os.z);
                    float n = noise(float2(a * 2.0, i.ws.y * 0.06 + t)) * 0.5 + noise(float2(a * 5.0, i.ws.y * 0.21 + t * 2.2)) * 0.5; float core = pow(e, 3);
                    col = _Color.rgb * e * (0.5 + 0.9 * n) + (0.35 + 0.65 * _Color.rgb) * core * 1.6 * _Core; col *= 1 - smoothstep(0.75, 1.0, i.uv.y) * 0.85;
                }
                else if (_Mode < 4.5)
                {
                    float r = length(i.uv * 2 - 1); float n = noise(i.ws.xz * 1.1 + t) * 0.5 + noise(i.ws.xz * 3.7 - t) * 0.5; float ring = smoothstep(0.80, 0.955, r) * smoothstep(1.0, 0.965, r) + 0.10 * smoothstep(0.2, 0.9, r) * smoothstep(1.0, 0.9, r); col = _Color.rgb * ring * (0.5 + 1.2 * n);
                }
                else { float f = pow(1 - saturate(abs(dot(nn, view))), 3.0); return half4(_Color.rgb * f * 1.2, 1); }
                return half4(col * i.c.rgb * i.c.a * _Color.a * soft, 1);
            }
            ENDHLSL
        }
    }
}
