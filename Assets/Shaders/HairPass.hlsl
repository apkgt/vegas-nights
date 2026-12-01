#ifndef VEGAS_HAIR_PASS
#define VEGAS_HAIR_PASS
float hairSpec(float3 T, float3 H, float p) { float th = dot(T, H); return pow(max(sqrt(saturate(1 - th * th)), 1e-3), p) * smoothstep(-1, 0, th); }

void HairFragment(Varyings input, bool front : SV_IsFrontFace, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    float2 uv = input.uv; SurfaceData s; InitializeStandardLitSurfaceData(uv, s);
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    if (!front) input.normalWS = -input.normalWS;
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
    InitializeBakedGIData(input, inputData);
    // strands hang down along the surface; neighbouring strands differ a little, faded out before they get smaller than a pixel
    float3 N = inputData.normalWS, V = inputData.viewDirectionWS, T = normalize(float3(0, 1, 0) - N * N.y + float3(1e-4, 0, 0));
    float fw = fwidth(uv.x) * 90; float vary = (frac(sin(floor(uv.x * 90) * 12.9898) * 43758.5453) - .5) * saturate(1.3 - fw); s.albedo *= 1 + vary * .30; s.albedo *= lerp(.62, 1.06, saturate(uv.y * 1.6));      // darker towards the roots
    half4 color = UniversalFragmentPBR(inputData, s);
    Light sun = GetMainLight(inputData, half4(1, 1, 1, 1), CreateAmbientOcclusionFactor(inputData, s)); float at = sun.shadowAttenuation; float3 H = normalize(sun.direction + V); float nl = dot(N, sun.direction), wrap = saturate(nl * .6 + .4);
    float3 T1 = normalize(T + N * (_SpecColor.y + vary * .18)), T2 = normalize(T - N * (_SpecColor.y * 1.6 - vary * .18));
    color.rgb += sun.color * at * wrap * _SpecColor.x * (hairSpec(T1, H, 90) * .055 + hairSpec(T2, H, 24) * (s.albedo * .95 + .006));
    color.rgb += s.albedo * sun.color * at * _SpecColor.z * pow(saturate(dot(V, -sun.direction)), 3) * (1 - abs(dot(N, V))) * 1.4;
    color.rgb += inputData.bakedGI * hairSpec(T2, normalize(float3(0, 1, 0) + V), 14) * (s.albedo + .01) * _SpecColor.x * .35;
    color.rgb = MixFog(color.rgb, inputData.fogCoord); outColor = half4(color.rgb, s.alpha);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
