// Pictures of the 3D shop fronts for the ones too far away to be drawn in 3D: pass 0 colour, pass 1 lights, pass 2 gloss.
Shader "Hidden/Vegas/KitBake"
{
    Properties { _Pal ("Palette", 2D) = "white" {} _PalE ("Glow", 2D) = "black" {} _PalM ("Metal, gloss", 2D) = "black" {} _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Cull Back ZWrite On ZTest LEqual
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _Pal, _PalE, _PalM; float4 _Tint; float _Glass;
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 p : TEXCOORD2; };
        v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; o.n = v.normal; o.p = v.vertex.xyz; return o; }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag (v2f i) : SV_Target { if (_Glass > .5) return float4(.10, .13, .14, 1); float3 c = tex2D(_Pal, i.uv).rgb; float3 n = normalize(i.n); float l = .62 + .30 * n.y + .22 * saturate(-n.z) + .06 * n.x; float inside = saturate(i.p.z / 3.0); l *= i.p.z > .07 ? lerp(.62, .34, inside) : 1; c = c * l + saturate(tex2D(_PalE, i.uv).rgb * .10) * (i.p.z > .07 ? 1 : .4); return float4(c, 1); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag (v2f i) : SV_Target { if (_Glass > .5) return float4(0, 0, 0, 1); float3 e = tex2D(_PalE, i.uv).rgb; return float4(min(e * .62, 1), 1); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag (v2f i) : SV_Target { if (_Glass > .5) return float4(.1, 0, 0, .95); float4 m = tex2D(_PalM, i.uv); return float4(i.p.z > .07 ? 0 : m.r, 0, 0, i.p.z > .07 ? .9 : m.a); }
            ENDCG
        }
    }
}
