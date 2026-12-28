// A map that carries on from its own last picture: rings that spread from whatever moves in the water, and meet.
// X the height now, Y the height the frame before.
#include "../../ModTemplate/Shaders/Triforge.fxh"

float2 Before(float2 uv)
{
    float2 moved = floor(WorldOrigin) - floor(PreviousOrigin);   // (the view moved: the rings stay where they are in the world)
    return tex2D(PreviousSampler, uv + moved / SourceSize).rg;
}

float4 RingsPS(PixelInput input) : COLOR
{
    float2 uv = input.Uv, px = 1.0 / OutputSize;
    float2 here = Before(uv);
    if (Frames > 0.5)
    {
        float around = Before(uv + float2(px.x, 0.0)).x + Before(uv - float2(px.x, 0.0)).x
                     + Before(uv + float2(0.0, px.y)).x + Before(uv - float2(0.0, px.y)).x;
        here = float2((here.x + (here.x - here.y) + (around - 4.0 * here.x) * 0.22) * 0.985, here.x);
        for (int i = 0; i < MAX_RIPPLES; i++)
            here.x += Ripples[i].w * step(Ripples[i].z, 0.02) * (1.0 - smoothstep(1.0, 4.0, length(uv * SourceSize - Ripples[i].xy))) * 0.25;
    }
    float4 info = tex2D(WaterInfoSampler, uv);   // (not WaterAt: where Link swims, he hides the water, and no ring would leave him)
    here *= step(0.004, info.g + info.b);
    return float4(clamp(here, -2.0, 2.0), 0.0, 1.0);
}
TECHNIQUE(Rings, RingsPS)
