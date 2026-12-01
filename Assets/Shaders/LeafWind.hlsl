#ifndef VEGAS_LEAF_WIND
#define VEGAS_LEAF_WIND
float _VegasWind;
float3 LeafWind(float3 p)
{
    float3 w = GetObjectToWorldMatrix()._m03_m13_m23; float ph = dot(w.xz, float2(.37, .71)), h = saturate(p.y / max(_SpecColor.x, .1)), r = length(p.xz), t = _Time.y;
    float gust = .55 + .45 * sin(t * .31 + w.x * .02) * sin(t * .23 + w.z * .017); float2 sway = float2(sin(t * .9 + ph) + .4 * sin(t * 2.1 + ph * 1.7), cos(t * .8 + ph * 1.3) + .4 * sin(t * 1.9 + ph)) * (h * h * _SpecColor.y * gust);
    float3 fl = float3(sin(t * 3.1 + p.x * 2.3 + p.y * 1.1 + ph), sin(t * 2.6 + p.z * 2.1 + p.x + ph * 2), cos(t * 3.4 + p.z * 1.7 + p.y * .9 + ph)) * (_SpecColor.z * saturate(r * .35) * gust);
    return p + float3(sway.x, 0, sway.y) + fl;
}
#endif
