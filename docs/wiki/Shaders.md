# Shaders

A mod can add its own shaders to the game's picture: before one of the engine's steps, after it, or in its place. A water,
a light, a fog, a filter, a screen effect. A shader changes the picture only, never the game.

## A first shader

`Shaders/Warm.fx`, in the mod's project:

```hlsl
#include "Triforge.fxh"

float Strength;   // the mod's own value

float4 WarmPS(PixelInput input) : COLOR
{
    float3 c = PictureAt(input.Uv);
    return Result(lerp(c, c * float3(1.15, 1.0, 0.8), Strength), input.Uv);
}
TECHNIQUE(Warm, WarmPS)
```

In the mod's `Load`:

```csharp
ModShader warm = context.AddShader("Shaders/Warm.mgfx", ShaderStep.Grade, ShaderPlace.After);
warm.Set("Strength", 0.5f);
```

The build compiles each `.fx` file of the `Shaders` folder to a `.mgfx` file beside the mod's library, and that is the file
the mod names. `Shaders/Triforge.fxh` comes with the mod template and says everything a shader may read.

## The steps

The picture goes through these steps, in this order (`ShaderStep`):

| Step | What the engine does there |
|---|---|
| `Filter` | The player's filter (Sharp, xBRZ...), from the game's pixels to the screen's size |
| `Water` | The HD water. Drawn only when there is water in the picture |
| `Lights` | The flames, the lamp, the dark rooms |
| `Atmosphere` | The clouds' shadows, the mist, the rain, the soft shadows |
| `Grade` | The mods' colors, night, weather and fog |
| `Hud` | The HUD laid over the finished world. A shader goes before it or after it, not in its place |
| `Screen` | The player's screen effect (CRT, Scanlines...) |
| `Map` | The HD world map (Real world, Parchment), instead of all from `Filter` to `Grade`: see [Over the world map](#over-the-world-map) |

And where a shader goes by its step (`ShaderPlace`):

- `Before`, `After`: added to what the engine does. Several shaders in one place are drawn one after the other, in the order added.
- `Instead`: the engine's own step is not drawn. It comes back when the shader is off (`On = false`) or fails. The shader is
  drawn even when the player has the engine's effect off. When several mods take one place, the last one added that is on is drawn.

The steps up to `Hud` with `Before` belong to the world: they are drawn where Link is, not over the maps, the title screen
or the file select. End them with `Result(color, input.Uv)`, which leaves the HUD and the texts alone and follows the game's fades.
`Map` is the world map's own step. From `Hud` with `After`, the shader has the whole picture: read it with `WholePictureAt` and end with `WholeResult`.

## What a shader can read

Name it and the engine gives it. The engine makes only the maps some shader uses.

- **The picture:** `PictureAt(uv)`, `SourceSize` (in the game's pixels), `OutputSize` (in the screen's).
- **Where and when:** `Time`, `WorldAt(uv)`, `LinkPlace`, `Indoors`, `Outdoors`, `DarkWorld`, `Raining`, `NightLevel`, `CloudCover`.
- **The water:** `WaterAt(uv)` (1 where Link swims, 0.6 where he walks, 0 no water), `WaterInfoTexture` (the shore, how far it is),
  `WaterTintTexture`, `WaterDeepTexture` and `WaterShallowTexture` (its colors), `WaterReflectionTexture` (the characters mirrored), `Ripples`
  (the rings Link and the creatures leave).
- **The light:** `LightMapTexture` (the flames, dark rooms, shadows).
- **What drew each pixel:** `LayerAt(uv)`: `LAYER_BG2` the ground, `LAYER_SPRITE` Link and the creatures, `LAYER_HUD`, `LAYER_BG1`, `LAYER_BACKDROP`...
- **A noise that repeats:** `NoiseAt(p)`.

`Triforge.fxh` says what each channel holds. Use `WorldAt` for a pattern that must stay on the ground as the view moves.

## Over the world map

A shader of the step `Map` is drawn over the HD world map, with `After`: a weather, the night, a border. The marks are in the picture
already, and the HUD's line of keys comes over it.

```hlsl
#include "Triforge.fxh"

float2 Middle;   // a place of the world, in its pixels

float4 FogPS(PixelInput input) : COLOR
{
    float2 place = MapPlaceAt(input.Uv);
    float fog = saturate(1.0 - length(place - Middle) / 700.0) * MapSky * (1.0 - 0.8 * MapMarkAt(input.Uv));
    return Result(lerp(PictureAt(input.Uv), 0.9, fog), input.Uv);
}
TECHNIQUE(Fog, FogPS)
```

```csharp
using Microsoft.Xna.Framework;

ModShader fog = context.AddShader("Shaders/Fog.mgfx", ShaderStep.Map, ShaderPlace.After);
fog.Drawing = s => s.Set("Middle", new Vector2(Game.Link.X, Game.Link.Y));
```

- `MapPlaceAt(uv)`: the place of the world under a pixel, 0 to 4096 across and down. It stays right as the player zooms and moves, and while the
  camera rises from the place Link is in and comes back.
- `MapSky`: 0 to 1 as the camera rises. What is in the sky is multiplied by it. `MapRise` is the whole way up.
- `MapMarkAt(uv)`: 1 on one of the game's marks. Draw thinner there, so that the player still finds Link.
- `DarkWorld`, `MapParchment` (1 on the Parchment), `Time`, `NoiseAt(p)`.

To draw a sky of the mod's own, take the engine's away: `Game.World.Map.Look.Clouds = 0` and `Look.AreaWeather = false`. The game's own map
(Original, Original HD) has no `Map` step: `Game.World.Map.Style` says which one the player chose.

## The mod's own values and pictures

Declare them in the shader, give them with `Set`: a `float`, a `Vector2`, `Vector3` or `Vector4`, a `Matrix`, an array, a picture.
`Drawing` is called just before each picture, for the values that follow it:

```csharp
ModShader water = context.AddShader("Shaders/Water.mgfx", ShaderStep.Water);
water.Set("WavesTexture", context.LoadShaderTexture("Content/waves.png"));
water.Drawing = s => s.Set("Dark", (float)Game.Time.SunDarkness);
```

`ShaderTexture` can also be made from the mod's own pixels or numbers, and changed with `SetPixels`. With `mipmaps: true`
it gets smaller copies, and stays clean where it is drawn smaller than it is.

## A picture drawn by a shader

`AddShaderMap` adds a picture that a shader draws first, for the others to read: a blur, or a light worked out once at a
small size. It may read what it drew the time before (`PreviousTexture`), so waves can spread from one picture to the next.

```csharp
ModShader water = context.AddShader("Shaders/Water.mgfx", ShaderStep.Water);
ShaderMap rings = context.AddShaderMap("Shaders/Rings.mgfx", scale: 1f, precise: true);
water.Set("RingsTexture", rings);
```

Move what comes from `PreviousTexture` by `WorldOrigin - PreviousOrigin`, or it slides along with the view. `Frames` says how many of the
game's frames went by: 0 for a picture between two frames, when nothing should advance.

## When a shader fails

A file that cannot be read, a value of the wrong kind, a `Drawing` that throws: it is written once to `Mods/mods.log`, the shader
is left out and the engine's own step comes back. `Failed` tells the mod. A value the shader does not have, or does not use, is only a
warning. `Reload()` reads the file again, after compiling it anew while the game runs.

## The compiler

- The first build of a mod with an `.fx` file fetches MonoGame's compiler (`dotnet-mgfxc`) from nuget.org into the project's `.triforge` folder.
  A mod without shaders fetches nothing.
- It runs on Windows. On Linux and macOS MonoGame's needs Wine, or `-p:TriforgeShaderCompiler="command"` names another one.
- Players need nothing: the package holds the compiled files.
- **A project made from an older template:** copy `Triforge.Shaders.targets` and `Shaders/Triforge.fxh` from a new template into it, and add
  `<Import Project="Triforge.Shaders.targets" />` to the `.csproj`.

## Good to know

- Phones draw these too. What is worked out for each pixel is what they pay: put anything soft in a small `ShaderMap`.
- Give the player an option to turn it off (`On`).
- The game's own pixels are never in the mod: a shader reads them from the picture as the game runs.
