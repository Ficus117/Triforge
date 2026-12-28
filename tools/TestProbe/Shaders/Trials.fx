// Small shaders for each step, a technique each.
#include "../../ModTemplate/Shaders/Triforge.fxh"

float3 Tint;
float Table[4];
Texture2D OwnTexture;
sampler2D OwnSampler = sampler_state { Texture = <OwnTexture>; AddressU = Wrap; AddressV = Wrap; MinFilter = Point; MagFilter = Point; MipFilter = Point; };

float4 TintPS(PixelInput input) : COLOR { return Result(PictureAt(input.Uv) * Tint, input.Uv); }
TECHNIQUE(World, TintPS)

float4 WholePS(PixelInput input) : COLOR { return WholeResult(WholePictureAt(input.Uv) * Tint); }
TECHNIQUE(Whole, WholePS)

// the game's own pixels, before the filter: its colors turned round
float4 PixelsPS(PixelInput input) : COLOR { return float4(tex2D(PictureSampler, input.Uv).brg, 1.0); }
TECHNIQUE(Pixels, PixelsPS)

// a picture of the mod's own, on the ground, and an array
float4 GroundPS(PixelInput input) : COLOR
{
    float4 own = tex2D(OwnSampler, WorldAt(input.Uv) / 32.0);
    int which = (int)fmod(WorldAt(input.Uv).x / 32.0, 4.0);
    return Result(lerp(PictureAt(input.Uv), own.rgb * Table[which], own.a * 0.5), input.Uv);
}
TECHNIQUE(Ground, GroundPS)

// a light around Link, everything else dark (in the lights' place)
float4 LampPS(PixelInput input) : COLOR
{
    float d = length(input.Uv * SourceSize - LinkPlace);
    return Result(PictureAt(input.Uv) * lerp(1.0, 0.2, smoothstep(30.0, 70.0, d)), input.Uv);
}
TECHNIQUE(Lamp, LampPS)

// what drew each pixel, a color each: BG1 red, the ground green, the HUD white, the sprites blue, a mod's picture yellow, a flame orange, nothing black
float4 LayersPS(PixelInput input) : COLOR
{
    float l = LayerAt(input.Uv);
    float3 c = l < 0.5 ? float3(1, 0, 0) : l < 1.5 ? float3(0, 0.6, 0) : l < 2.5 ? float3(1, 1, 1) : l > 3.5 && l < 4.5 || l > 5.5 && l < 6.5 ? float3(0, 0, 1)
             : l > 6.5 && l < 7.5 ? float3(1, 1, 0) : l > 7.5 && l < 8.5 ? float3(1, 0.5, 0) : float3(0, 0, 0);
    return WholeResult(lerp(WholePictureAt(input.Uv), c, 0.8));
}
TECHNIQUE(Layers, LayersPS)

// a fine checkerboard drawn far smaller than it is, on the ground alone: an even gray with its smaller copies, dots without them
sampler2D SmallSampler = sampler_state { Texture = <OwnTexture>; AddressU = Wrap; AddressV = Wrap; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear; };
float4 SmallPS(PixelInput input) : COLOR
{
    float3 own = tex2D(SmallSampler, input.Uv * SourceSize / 40.0).rgb;
    return Result(abs(LayerAt(input.Uv) - LAYER_BG2) < 0.5 ? own : PictureAt(input.Uv), input.Uv);
}
TECHNIQUE(Small, SmallPS)

// the HD world map: the borders of its areas in white, thinner on the game's marks; what is past the world's edges reddened
float4 MapGridPS(PixelInput input) : COLOR
{
    float2 place = MapPlaceAt(input.Uv);
    float2 far = abs(frac(place / 512.0 + 0.5) - 0.5) * 512.0;
    float on = step(min(far.x, far.y), 5.0) * (1.0 - 0.9 * MapMarkAt(input.Uv)) * MapRise;
    float outside = step(0.5, abs(place.x / 4096.0 - 0.5)) + step(0.5, abs(place.y / 4096.0 - 0.5));
    float3 c = PictureAt(input.Uv) * lerp(float3(1, 1, 1), float3(1, 0.6, 0.6), saturate(outside) * MapSky);
    return Result(lerp(c, float3(1, 1, MapParchment), on), input.Uv);
}
TECHNIQUE(MapGrid, MapGridPS)
