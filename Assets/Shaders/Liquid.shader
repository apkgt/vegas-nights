// Drink in a bottle or glass: everything above the liquid's surface (a plane that sloshes, set per bottle by Drinks.cs) is cut away.
// The back faces seen through the cut are the surface itself; a thin band of foam where it meets the glass, bubbles rising (fizz).
Shader "Vegas/Liquid"
{
    Properties
    {
        _Color("Liquid", Color) = (.55, .3, .06, .82) _Top("Surface", Color) = (.75, .5, .16, .92) _Foam("Foam", Color) = (1, .97, .9, 1)
        _Plane("Surface plane (normal, distance)", Vector) = (0, 1, 0, 0) _Fizz("Fizz", Float) = 1 _Level("Level 0..1", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+1" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Liquid" Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex V
            #pragma fragment F
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Color, _Top, _Foam, _Plane; float _Fizz, _Level;
            CBUFFER_END
            struct A { float3 p : POSITION; float3 n : NORMAL; };
            struct O { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 os : TEXCOORD1; float3 n : TEXCOORD2; };
            O V(A a) { O o; o.ws = TransformObjectToWorld(a.p); o.os = a.p; o.cs = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(a.n); return o; }
            float H(float3 p) { p = frac(p * .3183099 + .1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            half4 F(O i, bool front : SV_IsFrontFace) : SV_Target
            {
                float d = dot(i.ws, _Plane.xyz) - _Plane.w; clip(-d);
                Light L = GetMainLight(); half3 n = normalize(front ? i.n : _Plane.xyz); half3 v = normalize(GetWorldSpaceViewDir(i.ws));
                half4 c = front ? _Color : _Top; half lit = .45 + .55 * saturate(dot(n, L.direction)); half rim = pow(1 - saturate(dot(n, v)), 3);
                c.rgb = c.rgb * (lit * L.color + SampleSH(n) * .6) + rim * .25;
                // bubbles: a grid of points rising through the liquid, more when it was just shaken
                float3 q = i.os * 55; q.y -= _Time.y * (2.2 + _Fizz * 2); float3 cell = floor(q); float r = H(cell); float3 f = frac(q) - .5 - (float3(H(cell + 3), 0, H(cell + 7)) - .5) * .6;
                half bub = step(r, .18 * saturate(_Fizz + .25)) * smoothstep(.16, .05, length(f));
                c.rgb = lerp(c.rgb, half3(1, 1, 1), bub * .65); c.a = saturate(c.a + bub * .2);
                // foam where the surface is
                half foam = saturate(1 - abs(d) / (.004 + .006 * saturate(_Fizz)));
                c = lerp(c, _Foam, foam * (front ? .9 : .5));
                return c;
            }
            ENDHLSL
        }
    }
}
