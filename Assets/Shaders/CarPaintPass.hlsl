#ifndef VEGAS_CARPAINT_PASS
#define VEGAS_CARPAINT_PASS
#include "CityRay.hlsl"
float pH(float3 p) { p = frac(p * float3(.1031, .11369, .13787)); p += dot(p, p.yzx + 19.19); return frac((p.x + p.y) * p.z); }
float pN(float3 p) { float3 i = floor(p), f = p - i; f = f * f * (3 - 2 * f); return lerp(lerp(lerp(pH(i), pH(i + float3(1, 0, 0)), f.x), lerp(pH(i + float3(0, 1, 0)), pH(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(pH(i + float3(0, 0, 1)), pH(i + float3(1, 0, 1)), f.x), lerp(pH(i + float3(0, 1, 1)), pH(i + float3(1, 1, 1)), f.x), f.y), f.z); }

void CarPaintFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData s; InitializeStandardLitSurfaceData(input.uv, s);
    float3 op = TransformWorldToObject(input.positionWS); float3 V = normalize(_WorldSpaceCameraPos - input.positionWS), N = normalize(input.normalWS); float dist = length(_WorldSpaceCameraPos - input.positionWS); half nv = saturate(dot(N, V));
    // the colour deepens towards the edges; pearl paints shift a little warmer
    s.albedo *= lerp(half3(.62, .62, .64), half3(1.06, 1.06, 1.05), pow(nv, .7)); s.albedo = lerp(s.albedo, s.albedo * half3(1.12, 1.0, .88), _SpecColor.z * (1 - nv));
    // metallic flakes: tiny facets that sparkle near the camera (faded out before they get smaller than a pixel)
    float px = length(fwidth(op)); float fk = saturate(1.15 - px * 620 * 1.1); float3 fp = op * 620; float3 fi = floor(fp); float3 rn = float3(pH(fi), pH(fi + 17.1), pH(fi + 51.7)) - .5; half spark = pow(saturate(dot(normalize(N + rn * .5), V)), 24);
    s.albedo *= 1 + (spark * .9 - .12) * _SpecColor.x * fk;
    // dust and road film low on the body and in the wheel wash
    float low = saturate(.55 - op.y) * 1.25 + saturate(-N.y) * .25; float grime = saturate(low * (.35 + pN(op * float3(3.1, 6.3, 2.7)) * .9 + pN(op * float3(1.2, 2, 1.1)) * .4) + (pN(op * 1.7) - .58) * .35) * _SpecColor.y;
    s.albedo = lerp(s.albedo, half3(.30, .265, .215), grime * .55); s.smoothness *= 1 - grime * .55; s.metallic *= 1 - grime * .8;
#if defined(_CLEARCOAT)
    s.clearCoatMask = 1 - grime * .75; s.clearCoatSmoothness = .965 - grime * .25;
#endif
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
    // orange peel: the lacquer is not a perfect mirror
    float3 pp = op * 260; float3 peel = float3(pN(pp), pN(pp + 13), pN(pp + 29)) - .5; inputData.normalWS = normalize(inputData.normalWS + peel * .009 * saturate(1.2 - px * 260 * 1.2));
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, s, inputData);
#endif
    InitializeBakedGIData(input, inputData);
    half4 color = UniversalFragmentPBR(inputData, s); color.rgb = CityRay(color.rgb, inputData.positionWS, inputData.normalWS, inputData.viewDirectionWS, inputData.normalizedScreenSpaceUV, half3(.05, .05, .05), .95h, s.occlusion); color.rgb = MixFog(color.rgb, inputData.fogCoord); outColor = half4(color.rgb, 1);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
