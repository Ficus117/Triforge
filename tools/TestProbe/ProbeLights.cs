using Triforge.Api;

namespace Probe;

/// <summary>
/// PLIGHTS=N: a dark night and N of the world's lights around Link, outdoors, each its color, its reach and its flicker (the
/// engine draws a few of them in a shorter pass than many: HdLayers.FewLights).
/// </summary>
internal static class ProbeLights
{
    public static void Start(ModContext ctx)
    {
        if (!Game.Launch.TryGet("PLIGHTS", out int count))
            return;
        LightColor[] colors = { LightColor.Lantern, LightColor.Fire, LightColor.Moon, LightColor.Magic, LightColor.Crystal, LightColor.White };
        bool put = false;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (put || !Game.World.IsPlaying || !Game.World.IsOutdoorsOnScreen)
                return;
            put = true;
            Game.Graphics.Grade.Darkness = 0.8f;
            for (int i = 0; i < count; i++)
            {
                double turn = i * 2 * Math.PI / Math.Max(1, count);
                Game.World.Lights.Outdoors(Game.Link.X + 8 + (int)(80 * Math.Cos(turn)), Game.Link.Y + 12 + (int)(60 * Math.Sin(turn)), 26 + i % 4 * 6,
                    colors[i % colors.Length], flicker: i % 3 * 0.5f, darkWorld: Game.World.IsDarkWorld);
            }
            ctx.Log($"lights: {count} around Link");
        });
    }
}
