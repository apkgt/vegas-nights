#ifndef VEGAS_FACADE_PASS
#define VEGAS_FACADE_PASS
#include "CityRay.hlsl"
// Rooms come from two 4 x 4 atlases (daylight / lamps on) rendered by Tools/blender_buildkit.py. Every cell is a photo of a room taken
// through its window wall from one room-depth away, so the back wall fills the middle half of the picture.
TEXTURE2D(_VegasRoomDay); SAMPLER(sampler_VegasRoomDay); TEXTURE2D(_VegasRoomNight); SAMPLER(sampler_VegasRoomNight); TEXTURE2D(_VegasCurtains); SAMPLER(sampler_VegasCurtains);
float _VegasDay;            // daylight that reaches a room, 0 at night

float fH(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float fN(float2 p) { float2 i = floor(p), f = p - i; f = f * f * (3 - 2 * f); return lerp(lerp(fH(i), fH(i + float2(1, 0)), f.x), lerp(fH(i + float2(0, 1)), fH(i + float2(1, 1)), f.x), f.y); }

void FacadeFragment(Varyings input, out half4 outColor : SV_Target0
#ifdef _WRITE_RENDERING_LAYERS
    , out uint outRenderingLayers : SV_Target1
#endif
)
{
    UNITY_SETUP_INSTANCE_ID(input);
    float2 uv0 = input.uv; float3 viewWS = normalize(_WorldSpaceCameraPos - input.positionWS);
    float3 N = normalize(input.normalWS), T = normalize(input.tangentWS.xyz), B = cross(N, T) * input.tangentWS.w;
    float3 v = float3(dot(viewWS, T), dot(viewWS, B), dot(viewWS, N));
#if defined(_PARALLAXMAP)
    ApplyPerPixelDisplacement(v, input.uv);
#endif
    SurfaceData s; InitializeStandardLitSurfaceData(input.uv, s);
    float2 grid = _SpecColor.xy, cell = uv0 * grid; float2 id = floor(cell), f = cell - id, dx = ddx(cell), dy = ddy(cell);
    float bayPx = 1.0 / max(1e-5, max(max(abs(dx.x), abs(dy.x)), max(abs(dx.y), abs(dy.y)))); float fade = saturate((bayPx - 7) / 16);
    float glass = smoothstep(.72, .86, s.smoothness); float vision = glass;
    // ---- weathering on the masonry: broad tone changes, rain streaks, dust at street level
    float along = dot(input.positionWS, T), hgt = input.positionWS.y;
    float broad = fN(float2(along, hgt) * .07) * .6 + fN(float2(along, hgt) * .31 + 7) * .4, streak = fN(float2(along * 1.7, hgt * .11 + 3)) * fN(float2(along * 5.3 + 11, hgt * .23));
    float3 dirt = lerp(1, float3(.80, .775, .74), saturate(streak * 1.5 - .12) * .55) * lerp(.93, 1.05, broad);
    dirt *= lerp(float3(.70, .66, .60), 1, saturate(hgt * .9 - .05 + fN(float2(along * 2.1, 1)) * .55));
    s.albedo *= lerp((half3)dirt, 1, glass * .75);
    // ---- glass: every pane is slightly out of true, so reflections break up the way they do on real towers
    if (glass > .01)
    {
        float2 q = float2(along, hgt); float2 pane = floor(q / float2(1.35, 1.8)); float2 tilt = float2(fH(pane), fH(pane + 31.7)) - .5; float2 wave = float2(fN(q * .9) - .5, fN(q * .8 + 19) - .5);
        s.normalTS = normalize(s.normalTS + half3((tilt * .016 + wave * .022) * glass, 0)); s.smoothness = lerp(s.smoothness, .955, glass);
        if (fade > .001 && _SpecColor.w > 0)
        {
            vision = glass * step(_SpecColor.z, frac(input.uv.y * grid.y)) * fade;
            // ray from the glass into the room box
            float3 bay = grid.y > 1.5 ? float3(4.0, 3.6, 5.0) : float3(8.0, 4.5, 8.0); float3 pos = float3(f * 2 - 1, -1), dir = float3(-v.x, -v.y, max(v.z, .03)) / bay;
            float3 inv = 1 / (abs(dir) < 1e-5 ? 1e-5 : dir), k = abs(inv) - pos * inv; float tHit = min(min(k.x, k.y), k.z); pos += tHit * dir; float depth = saturate(pos.z * .5 + .5);
            float2 ruv = clamp(pos.xy / (1 + depth) * .5 + .5, .012, .988); float h1 = fH(id + 3.7), h2 = fH(id + 41.3), h3 = fH(id + 87.1); if (h3 > .5) ruv.x = 1 - ruv.x;
            // what kind of rooms: 0 hotel, 1 offices, 2 apartments (atlas rows from the bottom: suites and corridors, apartments, offices, hotel rooms)
            float kind = floor(_Cutoff * 4 + .5), row = kind < .5 ? (h2 < .74 ? 3 : h2 < .93 ? 0 : 1) : kind < 1.5 ? (h2 < .9 ? 2 : 0) : (h2 < .8 ? 1 : 3), col = row < .5 && kind < .5 ? floor(h1 * 2) : floor(h1 * 4); if (grid.y < 1.5) { row = 2; col = floor(h1 * 4); }
            float2 ruvA = (float2(col, row) + ruv) * .25; float2 gx = dx * .22, gy = dy * .22;
            half3 rd = SAMPLE_TEXTURE2D_GRAD(_VegasRoomDay, sampler_VegasRoomDay, ruvA, gx, gy).rgb, rn = SAMPLE_TEXTURE2D_GRAD(_VegasRoomNight, sampler_VegasRoomNight, ruvA, gx, gy).rgb;
            // curtains hang just behind the glass
            float2 cuv = f - v.xy / max(v.z, .15) * float2(.12 / bay.x, .12 / bay.y); half4 cur = 0; if (grid.y > 1.5 && h2 + h1 * .37 > .55) cur = SAMPLE_TEXTURE2D_GRAD(_VegasCurtains, sampler_VegasCurtains, float2((floor(h3 * 4) + saturate(cuv.x)) * .25, saturate(cuv.y)), dx * float2(.25, 1), dy * float2(.25, 1)); cur.a *= vision;
            half3 F0 = lerp(half3(.045, .045, .045), s.albedo, s.metallic); half fr = pow(1 - saturate(v.z), 5); half3 through = saturate(1 - F0 * 1.15) * (1 - fr) * (1 - cur.a) * _SpecColor.w;
            half3 lamp = s.emission; half3 roomLight = rd * (half)_VegasDay * through + lamp * rn * 2.6 * (1 - cur.a * .55) + rn * .012 * through * (1 - saturate((half)_VegasDay * 4));
            s.emission = lerp(lamp, roomLight, vision);
            s.albedo = lerp(s.albedo, lerp(F0, cur.rgb * .55, cur.a), vision); s.metallic = lerp(s.metallic, 1 - cur.a, vision);
        }
    }
#ifdef LOD_FADE_CROSSFADE
    LODFadeCrossFade(input.positionCS);
#endif
    InputData inputData; InitializeInputData(input, s.normalTS, inputData);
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
