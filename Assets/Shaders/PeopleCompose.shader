// Builds a person's albedo (rgb) + smoothness (a) from the model's mask textures and an outfit.
// Same maths as compose_preview() in Tools/blender_people.py. Colours arrive in linear space.
Shader "Hidden/Vegas/PeopleCompose"
{
    Properties
    {
        _M1 ("Clothes + hair masks", 2D) = "black" {}
        _M2 ("Lips, brows, stubble, iris", 2D) = "black" {}
        _M3 ("Detail, AO, smoothness, sclera", 2D) = "gray" {}
        _M4 ("Sole, redness, pupil", 2D) = "black" {}
        _Photo ("Detail from reference pictures", 2D) = "gray" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _M1, _M2, _M3, _M4, _Photo; float _PhotoOn; float4 _RefSkin;
            float4 _Skin, _Shirt, _Pants, _Shoes, _Sole, _Hair, _Lips, _Iris;
            float _Beard, _Camo;
            float h2 (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vn (float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(h2(i), h2(i + float2(1, 0)), f.x), lerp(h2(i + float2(0, 1)), h2(i + float2(1, 1)), f.x), f.y); }
            // blocky desert camouflage in four tones around the garment colour
            float3 camo (float3 c, float2 uv) { float2 q = floor(uv * 190) / 190; float a = vn(q * 34) * .65 + vn(q * 80 + 9) * .35, b = vn(q * 26 + 31) * .6 + vn(q * 70 + 4) * .4; c = lerp(c, c * float3(.62, .56, .46), step(.56, a)); c = lerp(c, c * float3(1.28, 1.26, 1.2), step(.6, b)); return lerp(c, c * float3(.42, .40, .34), step(.74, a * .6 + b * .5)); }
            float4 frag (v2f_img i) : SV_Target
            {
                float4 m1 = tex2D(_M1, i.uv), m2 = tex2D(_M2, i.uv), m3 = tex2D(_M3, i.uv), m4 = tex2D(_M4, i.uv);
                float3 c = _Skin.rgb;
                c = lerp(c, c * float3(1.06, 0.80, 0.78), m4.g * 0.7);
                c = lerp(c, _Lips.rgb, m2.r);
                c = lerp(c, _Hair.rgb * 0.85, m2.g * 0.9);
                c = lerp(c, c * 0.58 + _Hair.rgb * 0.22, m2.b * _Beard);
                c = lerp(c, _Camo > .5 ? camo(_Shirt.rgb, i.uv) : _Shirt.rgb, m1.r);
                c = lerp(c, _Camo > .5 ? camo(_Pants.rgb, i.uv + .37) : _Pants.rgb, m1.g);
                c = lerp(c, _Shoes.rgb, m1.b);
                c = lerp(c, _Sole.rgb, m4.r);
                c = lerp(c, _Hair.rgb, m1.a);
                c = lerp(c, float3(0.80, 0.76, 0.72), m3.a);
                c = lerp(c, _Iris.rgb, m2.a);
                c = lerp(c, float3(0.01, 0.01, 0.01), m4.b);
                float shade = m3.r * 2.0 * (0.76 + 0.24 * m3.g); c *= lerp(shade, clamp(shade, .84, 1.08), _PhotoOn);      // beside the pictures the painted shading would look like stains
                // what the pictures show, relative to the average colour of each region, on top of this person's own colours
                float4 ph = tex2D(_Photo, i.uv); float3 det = ph.rgb * ph.rgb * 4; float3 b = lerp(_Skin.rgb, _RefSkin.rgb, saturate(m3.a + m2.a + m4.b)); float sole = m4.r, shoe = m1.b * (1 - sole);
                b = lerp(b, _Camo > .5 ? camo(_Shirt.rgb, i.uv) : _Shirt.rgb, m1.r); b = lerp(b, _Camo > .5 ? camo(_Pants.rgb, i.uv + .37) : _Pants.rgb, m1.g); b = lerp(b, _Shoes.rgb, shoe); b = lerp(b, _Sole.rgb, sole); b = lerp(b, _Hair.rgb, m1.a);
                float skinOnly = saturate(1 - (m1.r + m1.g + m1.b + m1.a + m4.r)) * saturate(1 - (m2.g * 1.5 + m2.r + m3.a + m2.a + m4.b * 2)); float dl = dot(det, float3(.3, .6, .1)); det = lerp(det, det * max(1, .60 / max(dl, .02)), skinOnly * saturate((.60 - dl) * 8) * .85);      // stray hairs in the pictures are not stubble
                c = lerp(c, b * det, ph.a * _PhotoOn);
                return float4(saturate(c), m3.b);
            }
            ENDCG
        }
    }
}
