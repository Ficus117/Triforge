// A small water in place of the HD water: the depths told apart, the shore, the rings behind whatever moves in it, the characters
// mirrored, a light that comes from where the mod says. A trial of the API, not a finished look.
#include "../../ModTemplate/Shaders/Triforge.fxh"

float2 LightFrom;            // which way the light comes from, on the ground
Texture2D WavesMap;          // Rings.fx: the rings spreading, X their height
sampler2D WavesSampler = sampler_state { Texture = <WavesMap>; };
float2 WavesSize;

float4 WaterPS(PixelInput input) : COLOR
{
    float2 uv = input.Uv;
    float3 before = PictureAt(uv);
    float water = WaterAt(uv);
    if (water < 0.02)
        return float4(before * Fade, 1.0);
    float2 at = WorldAt(uv);
    float4 info = tex2D(WaterInfoSampler, uv);

    // the waves' slope, and the rings' over it
    float2 slope = (NoiseAt((at + float2(7.0, 3.0) * Time) / 210.0).rg + NoiseAt((at - float2(4.0, 6.0) * Time) / 90.0).rg - 1.0) * 0.7;
    float2 px = 1.0 / WavesSize;
    slope += float2(tex2D(WavesSampler, uv + float2(px.x, 0.0)).r - tex2D(WavesSampler, uv - float2(px.x, 0.0)).r,
                    tex2D(WavesSampler, uv + float2(0.0, px.y)).r - tex2D(WavesSampler, uv - float2(0.0, px.y)).r) * 3.0;

    // where he walks: light, the bottom seen; where he swims: dark
    float4 deep = tex2D(WaterDeepSampler, uv), shallow = tex2D(WaterShallowSampler, uv);
    float3 own = tex2D(WaterTintSampler, uv).rgb;
    float3 color = water > 0.8 ? (deep.a > 0.0 ? deep.rgb : own) * lerp(0.85, 0.45, info.b)
                               : lerp((shallow.a > 0.0 ? shallow.rgb : own) * 1.15, before, 0.35);
    color *= 1.0 + dot(slope, LightFrom) * 0.5;

    float4 mirrored = tex2D(WaterReflectionSampler, uv + slope * 3.0 / SourceSize);
    color = lerp(color, mirrored.rgb * 0.8, mirrored.a * 0.7);
    color += pow(saturate(dot(normalize(float3(slope, 0.6)), normalize(float3(LightFrom, 1.2)))), 40.0) * 0.25;
    color = lerp(before, color, smoothstep(0.0, 0.5, info.g));
    return float4(lerp(saturate(color), before, White) * Fade, 1.0);
}
TECHNIQUE(Water, WaterPS)
