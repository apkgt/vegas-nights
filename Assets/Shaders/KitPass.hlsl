#ifndef VEGAS_KIT_PASS
#define VEGAS_KIT_PASS
#include "CityRay.hlsl"
float kH(float3 p) { p = frac(p * float3(.1031, .11369, .13787)); p += dot(p, p.yzx + 19.19); return frac((p.x + p.y) * p.z); }
float kN(float3 p) { float3 i = floor(p), f = p - i; f = f * f * (3 - 2 * f); return lerp(lerp(lerp(kH(i), kH(i + float3(1, 0, 0)), f.x), lerp(kH(i + float3(0, 1, 0)), kH(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(kH(i + float3(0, 0, 1)), kH(i + float3(1, 0, 1)), f.x), lerp(kH(i + float3(0, 1, 1)), kH(i + float3(1, 1, 1)), f.x), f.y), f.z); }
float _VegasNight;

void KitFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData s; InitializeStandardLitSurfaceData(input.uv, s);
    if (_SpecColor.w > .5)
    {
        // glass: premultiplied, the reflection on top at full strength
        s.albedo *= s.alpha; s.metallic = 0; s.emission = 0; InputData gi; InitializeInputData(input, s.normalTS, gi); InitializeBakedGIData(input, gi); half4 gc = UniversalFragmentPBR(gi, s); gc.rgb = CityRay(gc.rgb, gi.positionWS, gi.normalWS, gi.viewDirectionWS, gi.normalizedScreenSpaceUV, half3(.04, .04, .04), s.smoothness, 1); half fr = pow(1 - saturate(abs(dot(gi.normalWS, gi.viewDirectionWS))), 4); gc.rgb = MixFog(gc.rgb, gi.fogCoord);
        outColor = half4(gc.rgb, saturate(s.alpha + fr * .55));
#ifdef _WRITE_RENDERING_LAYERS
        outRenderingLayers = EncodeMeshRenderingLayer();
#endif
        return;
    }
    float3 p = input.positionWS; float px = length(fwidth(p)); float3 N = normalize(input.normalWS);
    float n1 = kN(p * 1.15), n2 = kN(p * 6.5), n3 = kN(p * 37), f3 = saturate(1.2 - px * 40), rough = 1 - s.smoothness;
    s.albedo *= lerp(1, (.86 + .24 * n1) * (.95 + .10 * n2) * lerp(1, .93 + .14 * n3, f3), _SpecColor.x);
    s.smoothness = saturate(s.smoothness + (n2 - .5) * .16 * _SpecColor.x - (n3 - .5) * .08 * f3 * _SpecColor.x);
    // dust settles on ledges and at street level; corners and undersides stay darker
    float up = saturate(N.y * 1.6 - .6), low = saturate(1 - p.y * .85); float dust = saturate((up * (.35 + .65 * n1) + low * (.30 + .5 * n2)) * _SpecColor.y);
    s.albedo = lerp(s.albedo, half3(.46, .40, .32) * (.8 + .3 * n2), dust * .5); s.smoothness *= 1 - dust * .6; s.metallic *= 1 - dust * .7;
    s.albedo *= lerp(1, .82, saturate(-N.y) * .7);
    s.emission *= _SpecColor.z;
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
    float3 bump = float3(kN(p * 21), kN(p * 21 + 31), kN(p * 21 + 67)) - .5; inputData.normalWS = normalize(inputData.normalWS + bump * .06 * rough * saturate(1.2 - px * 26) * _SpecColor.x);
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, s, inputData);
#endif
    InitializeBakedGIData(input, inputData);
    half4 color = UniversalFragmentPBR(inputData, s); color.rgb = CityRay(color.rgb, inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV, lerp(half3(.04, .04, .04), s.albedo, s.metallic), s.smoothness, s.occlusion); color.rgb = MixFog(color.rgb, inputData.fogCoord); outColor = half4(color.rgb, 1);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
