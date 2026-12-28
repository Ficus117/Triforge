using Microsoft.Xna.Framework;
using Triforge.Api;

namespace Probe;

/// <summary>
/// PSHADER=what[,what...]: shaders of the mod in the game's picture (ModContext.AddShader), the .fx files of Shaders/.
///   water   a water of its own in place of the HD one, with rings drawn on from one picture to the next (ShaderMap)
///   filter, pixels, water-, grade, hud, over, screen, last   a tint at each place: the filter's, before it, before the water, in the
///           grade's place, under the HUD, over it, in the screen effect's place, after it
///   lamp    a light around Link in place of the engine's lights
///   ground  a picture of the mod's own, moving, and an array of numbers
///   layers  what drew each pixel (LayerAt), a color each
///   mips, nomips   a picture drawn far smaller than it is, on the ground alone, with its smaller copies and without
///   map     over the HD world map: its areas' borders; the log tells how far a point is from itself, there and back (PlaceAt, PointOn)
///   bare    the engine's own clouds, fog and mist off, on the map and in the woods
///   each    all of those above and below that draw, one after the other (each:lamp,grade  only those)
///   two     two mods' shaders in the same place: the last one is drawn
///   blink   the water, one second out of two
///   throw   one that throws at its 100th picture, bad one whose file is no shader, wrong one given a value of another kind,
///   unknown one given a value it has not
/// </summary>
internal static class ProbeShaders
{
    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PSHADER") is not { } what)
            return;
        ctx.Log($"shaders: {what}");
        if (what.Split(':') is ["each", ..] each)
        {
            // (one after the other in a single run, PSHADERTURN frames each (else 20), from the second turn outdoors on)
            int turn = Game.Launch.Get("PSHADERTURN") is { } t ? int.Parse(t) : 20;
            string[] all = each.Length > 1 ? each[1].Split(',') : new[] { "water", "filter", "pixels", "water-", "grade", "hud", "over", "screen", "last", "lamp", "two", "ground" };
            var turns = all.Select(one => Add(ctx, one)).ToArray();
            foreach (var s in turns.SelectMany(t => t))
                s.On = false;
            int frames = 0;
            Game.Events.Frame.Ended.Subscribe(_ =>
            {
                if (!Game.World.IsOutdoorsOnScreen || ++frames % turn != 0)
                    return;
                int at = frames / turn - 1;
                for (int i = 0; i < turns.Length; i++)
                    foreach (var s in turns[i])
                        s.On = i == at;
                if (at >= 0 && at < all.Length)
                    ctx.Log($"shaders: {all[at]}, {frames} frames in the world");
            });
            return;
        }
        foreach (string one in what.Split(','))
            Add(ctx, one);
    }

    private static List<ModShader> Add(ModContext ctx, string what)
    {
        var added = new List<ModShader>();
        const string trials = "Shaders/Trials.mgfx";
        ModShader Tint(ShaderStep step, ShaderPlace place, string technique, float r, float g, float b)
        {
            var s = ctx.AddShader(trials, step, place).Set("Tint", new Vector3(r, g, b));
            s.Technique = technique;
            added.Add(s);
            return s;
        }
        switch (what)
        {
            case "water":
            case "blink":
            {
                var rings = ctx.AddShaderMap("Shaders/Rings.mgfx", 1f, precise: true);
                var water = ctx.AddShader("Shaders/Water.mgfx", ShaderStep.Water).Set("LightFrom", new Vector2(-0.6f, -0.8f)).Set("WavesMap", rings);
                water.Drawing = s => s.Set("WavesSize", new Vector2(Game.World.View.Width, Game.World.View.Height));
                added.AddRange(new[] { rings.Shader, water });
                int frames = 0;
                if (what == "blink")
                    Game.Events.Frame.Ended.Subscribe(_ => water.On = ++frames / 60 % 2 == 0);
                break;
            }
            case "filter": Tint(ShaderStep.Filter, ShaderPlace.Instead, "World", 1f, 0.7f, 0.7f); break;
            case "pixels": Tint(ShaderStep.Filter, ShaderPlace.Before, "Pixels", 1f, 1f, 1f); break;
            case "water-": Tint(ShaderStep.Water, ShaderPlace.Before, "World", 0.7f, 1f, 0.7f); break;
            case "grade": Tint(ShaderStep.Grade, ShaderPlace.Instead, "World", 0.7f, 0.7f, 1f); break;
            case "hud": Tint(ShaderStep.Hud, ShaderPlace.Before, "World", 1f, 0.8f, 0.5f); break;
            case "over": Tint(ShaderStep.Hud, ShaderPlace.After, "Whole", 1f, 0.8f, 0.5f); break;
            case "screen": Tint(ShaderStep.Screen, ShaderPlace.Instead, "Whole", 0.6f, 1f, 0.6f); break;
            case "last": Tint(ShaderStep.Screen, ShaderPlace.After, "Whole", 1f, 0.6f, 1f); break;
            case "lamp": Tint(ShaderStep.Lights, ShaderPlace.Instead, "Lamp", 1f, 1f, 1f); break;
            case "two":
                Tint(ShaderStep.Grade, ShaderPlace.Instead, "World", 1f, 0f, 0f);
                Tint(ShaderStep.Grade, ShaderPlace.Instead, "World", 0f, 1f, 0f);
                break;
            case "ground":
            {
                var pixels = new uint[64];
                var own = new ShaderTexture(8, 8, pixels);
                var s = ctx.AddShader(trials, ShaderStep.Hud, ShaderPlace.Before).Set("OwnTexture", own).Set("Table", new[] { 1f, 0.7f, 0.4f, 0.1f });
                s.Technique = "Ground";
                added.Add(s);
                int at = 0;
                s.Drawing = _ =>
                {
                    at++;
                    for (int i = 0; i < 64; i++)
                        pixels[i] = (i + at / 8) % 8 == 0 ? 0xff00ffffu : 0u;
                    own.SetPixels(pixels);
                };
                break;
            }
            case "map":
                Tint(ShaderStep.Map, ShaderPlace.After, "MapGrid", 1f, 1f, 1f);
                Game.Ui.Hud.AddFixed(p => BackAndForth(ctx, p));
                break;
            case "bare":
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    (Game.World.Map.Look.Clouds, Game.World.Map.Look.AreaWeather, Game.Graphics.Sky.HideMist) = (0, false, true);
                });
                break;
            case "layers": Tint(ShaderStep.Screen, ShaderPlace.After, "Layers", 1f, 1f, 1f); break;
            case "mips":
            case "nomips":
            {
                var board = new uint[512 * 512];
                for (int i = 0; i < board.Length; i++)
                    board[i] = (i % 512 / 3 + i / 512 / 3) % 2 == 0 ? 0xffffffffu : 0xff000000u;
                var s = Tint(ShaderStep.Filter, ShaderPlace.After, "Small", 1f, 1f, 1f);
                s.Set("OwnTexture", new ShaderTexture(512, 512, board, mipmaps: what == "mips"));
                break;
            }
            case "throw":
            {
                var s = Tint(ShaderStep.Water, ShaderPlace.Instead, "World", 1f, 0f, 1f);
                int pictures = 0;
                s.Drawing = _ => { if (++pictures == 100) throw new InvalidOperationException("the trial's own"); };
                break;
            }
            case "bad":
                File.WriteAllText(ctx.PathOf("Shaders/bad.mgfx"), "no shader at all");
                ctx.AddShader("Shaders/bad.mgfx", ShaderStep.Water);
                break;
            case "wrong": Tint(ShaderStep.Grade, ShaderPlace.Instead, "World", 1f, 0f, 1f).Set("Tint", Matrix.Identity); break;
            case "unknown": Tint(ShaderStep.Grade, ShaderPlace.Instead, "World", 1f, 1f, 1f).Set("Nothing", 1f); break;
        }
        return added;
    }

    private static int s_pictures;

    // A point of the window on the map, the world's place there, and that place's point again: the farthest of 81, in the window's pixels.
    private static void BackAndForth(ModContext ctx, Triforge.Presentation.Ui.UiPainter p)
    {
        if (!Game.World.Map.IsShown || s_pictures++ % 5 != 0)
            return;
        float most = 0;
        int seen = 0;
        for (int y = 1; y < 10; y++)
            for (int x = 1; x < 10; x++)
            {
                var at = new Vector2(p.Width * x / 10f, p.Height * y / 10f);
                if (Game.World.Map.PlaceAt(p, at) is not { } place || place.X < 0 || place.Y < 0 || place.X > 4095 || place.Y > 4095 ||
                    Game.World.Map.PointOn(p, (int)Math.Round(place.X), (int)Math.Round(place.Y)) is not { } back)
                    continue;
                seen++;
                most = Math.Max(most, Vector2.Distance(at, back));
            }
        ctx.Log($"map: {Game.World.Map.Style}, {seen} points there and back, {most:0.00} away at the most, shown {Game.World.Map.Presence:0.00}, sky {Game.World.Map.SkyPresence:0.00}, zoom {Game.World.Map.Zoom:0.00}");
    }
}
