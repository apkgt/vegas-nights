// Traced reflections for glossy materials (see CityRays.compute): replaces the probe's reflection where a ray hit something.
#ifndef VEGAS_CITY_RAY
#define VEGAS_CITY_RAY
TEXTURE2D(_CityRayTex); SAMPLER(sampler_CityRayTex); float4 _CityRayOn;
half3 CityRay(half3 color, float3 P, half3 N, half3 V, float2 suv, half3 F0, half smoothness, half occlusion)
{
    if (_CityRayOn.x < .5 || smoothness < .35) return color; half rough = 1 - smoothness; half lod = .35 + rough * _CityRayOn.y; half4 r = SAMPLE_TEXTURE2D_LOD(_CityRayTex, sampler_CityRayTex, suv, lod); if (r.a < .01) return color; r.rgb /= max(r.a, .05);
    half nv = saturate(dot(N, V)); half3 F = F0 + (max(smoothness.xxx, F0) - F0) * pow(1 - nv, 5); half3 probe = GlossyEnvironmentReflection(reflect(-V, N), P, rough, 1.0h, suv); half k = r.a * smoothstep(.35, .6, smoothness); return color + (r.rgb - probe) * F * occlusion * k / (1 + rough * rough * .5);
}
#endif
