#ifndef VEGAS_LEAF_PASS
#define VEGAS_LEAF_PASS
#include "Assets/Shaders/LeafWind.hlsl"
Varyings LeafVertex(Attributes input) { UNITY_SETUP_INSTANCE_ID(input); input.positionOS.xyz = LeafWind(input.positionOS.xyz); return LitPassVertex(input); }

void LeafFragment(Varyings input, bool front : SV_IsFrontFace, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData s; InitializeStandardLitSurfaceData(input.uv, s);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
    float3 w = GetObjectToWorldMatrix()._m03_m13_m23; half v = frac(sin(dot(w.xz, float2(12.9898, 78.233))) * 43758.5453); s.albedo *= lerp(half3(.82, .86, .8), half3(1.12, 1.06, .92), v);
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, s, inputData);
#endif
    InitializeBakedGIData(input, inputData);
    half4 color = UniversalFragmentPBR(inputData, s);
    Light sun = GetMainLight(inputData, half4(1, 1, 1, 1), CreateAmbientOcclusionFactor(inputData, s)); half nl = dot(inputData.normalWS, sun.direction), at = sun.shadowAttenuation;
    half thru = saturate(-nl * .7 + .35) * (.45 + .55 * pow(saturate(dot(inputData.viewDirectionWS, -sun.direction)), 2)); color.rgb += s.albedo * half3(1.05, 1.15, .55) * sun.color * (thru * at * _SpecColor.w * .55);
    color.rgb += s.albedo * inputData.bakedGI * (.55 * _SpecColor.w);      // leaves let the sky through from behind as well
    color.rgb = MixFog(color.rgb, inputData.fogCoord); outColor = half4(color.rgb, s.alpha);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
