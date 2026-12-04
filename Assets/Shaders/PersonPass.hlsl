#ifndef VEGAS_PERSON_PASS
#define VEGAS_PERSON_PASS
TEXTURE2D(_M1); SAMPLER(sampler_M1); TEXTURE2D(_M3); SAMPLER(sampler_M3);
// per person, from BodyLife (MaterialPropertyBlock; zero = as painted): how sweaty or wet they are, and a turn of their clothes' colours
float _Sweat; float4 _Vary;      // _Vary: x shirt hue turn, y trousers hue turn (radians), z cloth brightness change, w skin tone change
half3 HueTurn(half3 c, half a) { const half3 k = half3(.57735, .57735, .57735); half ca = cos(a); return c * ca + cross(k, c) * sin(a) + k * dot(k, c) * (1 - ca); }
float PHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float PNoise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(PHash(i), PHash(i + float2(1, 0)), f.x), lerp(PHash(i + float2(0, 1)), PHash(i + 1), f.x), f.y); }

void PersonFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    SurfaceData s; InitializeStandardLitSurfaceData(input.uv, s);
    half4 m1 = SAMPLE_TEXTURE2D(_M1, sampler_M1, input.uv); half sclera = SAMPLE_TEXTURE2D(_M3, sampler_M3, input.uv).a;
    // real skin is never as bright as paper: hold the light tones back a little
    half cloth = saturate(m1.r + m1.g), skin = saturate(1 - m1.r - m1.g - m1.b - m1.a) * (1 - sclera);
    half visitor = step(.5, _SpecColor.w); if (visitor > .5) { skin = m1.b; cloth = 0; s.metallic = m1.a; s.occlusion = lerp(1, m1.r, _OcclusionStrength); s.emission = m1.g * _EmissionColor.rgb; }
    s.albedo = lerp(s.albedo, s.albedo * half3(.86, .83, .81), skin * (1 - visitor));
    // a person of their own: the pooled clothes turned to other colours, a lighter or darker skin
    half own = 1 - visitor; s.albedo = lerp(s.albedo, saturate(HueTurn(s.albedo, _Vary.x) * (1 + _Vary.z)), m1.r * own); s.albedo = lerp(s.albedo, saturate(HueTurn(s.albedo, _Vary.y) * (1 + _Vary.z * .6)), m1.g * own); s.albedo *= 1 + _Vary.w * skin * own;
    // sweat (or water after a swim): skin turns glossy with beads, the shirt gets dark damp patches
    half beads = 0;
    if (_Sweat > .01)
    {
        float2 suv = input.uv; half patch = PNoise(suv * 7.0) * .65 + PNoise(suv * 19.0) * .35; half damp = saturate((patch - (1 - _Sweat * .85)) * 3.5) * cloth;
        s.albedo *= 1 - damp * .38; s.smoothness = lerp(s.smoothness, .62, damp);
        float2 cell = floor(suv * 260.0); half r = PHash(cell); float2 f = frac(suv * 260.0) - .5; beads = step(1 - _Sweat * .16, r) * smoothstep(.42, .1, length(f)) * skin;
        s.smoothness = lerp(s.smoothness, max(s.smoothness, .9), skin * saturate(_Sweat * 1.4)); s.smoothness = max(s.smoothness, beads);
    }
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
#if defined(_DBUFFER)
    ApplyDecalToSurfaceData(input.positionCS, s, inputData);
#endif
    InitializeBakedGIData(input, inputData);
    half4 color = UniversalFragmentPBR(inputData, s);
    // ---- skin: light scatters under the surface, red furthest, so the shadow edge is soft and warm and thin parts glow from behind
    Light sun = GetMainLight(inputData, half4(1, 1, 1, 1), CreateAmbientOcclusionFactor(inputData, s)); half nl = dot(inputData.normalWS, sun.direction), at = sun.shadowAttenuation * sun.distanceAttenuation;
    half3 w = lerp(half3(.40, .17, .09), half3(.10, .32, .22), visitor), wrapped = saturate((nl + w) / (1 + w)); wrapped *= wrapped * .35 + .65; half3 atS = lerp(half3(at, at, at), lerp(half3(pow(max(at, 1e-3), .62), at, at), half3(at, pow(max(at, 1e-3), .62), at), visitor), .85);
    half3 scatter = wrapped * atS - saturate(nl) * at; half nv = saturate(dot(inputData.normalWS, inputData.viewDirectionWS)); half back = pow(saturate(dot(inputData.viewDirectionWS, -sun.direction)), 4) * (1 - nv) * at;
    color.rgb += skin * _SpecColor.x * s.albedo * sun.color * (max(scatter, 0) * .8 + back * lerp(half3(.45, .10, .04), half3(.05, .42, .22), visitor));
    color.rgb += skin * _SpecColor.x * s.albedo * lerp(half3(.05, .011, .006), half3(.008, .05, .028), visitor) * inputData.bakedGI * (1 - nv * .6);
    // ---- cloth: fibres catch light at grazing angles
    half fuzz = pow(1 - nv, 3.2); color.rgb += cloth * _SpecColor.y * fuzz * (s.albedo * .7 + .035) * (inputData.bakedGI + sun.color * saturate(nl * .6 + .4) * at * .35);
    // ---- oily highlight on skin: a second, sharper lobe
    half3 H = SafeNormalize(float3(sun.direction) + float3(inputData.viewDirectionWS)); half nh = saturate(dot(inputData.normalWS, H)); color.rgb += skin * _SpecColor.x * sun.color * at * saturate(nl) * pow(nh, 70) * .10 * s.smoothness;
    color.rgb += (skin * _Sweat * .7 + beads * 1.6) * sun.color * at * saturate(nl) * pow(nh, 140) * .5;
    color.rgb = MixFog(color.rgb, inputData.fogCoord); outColor = half4(color.rgb, 1);
#ifdef _WRITE_RENDERING_LAYERS
    outRenderingLayers = EncodeMeshRenderingLayer();
#endif
}
#endif
