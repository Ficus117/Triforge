using System.Linq;
using Triforge.Api;

namespace Probe;

/// <summary>
/// PSTYLES=what[,what...]: pictures in a style and particles (Game.Graphics.DrawWorld with a PictureStyle, AddParticles).
///   plain    three pictures around Link without a style; `styled`: the same with one that changes nothing: the same picture to the pixel
///   card     the game's own animals see-through, as light, turned, resized, tinted, in rows above Link
///   over     a see-through sheet over all the view, half behind the roofs (priority 1), half before all (3): what covers it, in every layer (PSTYLESO: its opacity)
///   ghosts   three see-through Poes that sway above Link, one three times its size
///   front    see-through before Link and behind him
///   smoke    smoke from PSTYLESAT=x:y[:x:y...] (world pixels), else from above Link
///   sparks   a fire's sparks and its glow at PSTYLESAT, else beside Link
///   magic    a ring of light around Link
///   leaves   leaves in the wind over all the view
///   dust     dust under Link's feet as he walks
///   many     PSTYLESN particles (1000) around Link, for the time they take
///   throw    a function that throws: the system goes off, the picture stays
/// </summary>
internal static class ProbeStyles
{
    private static double s_time;
    private static bool s_told;

    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PSTYLES") is not { } what)
            return;
        ctx.Log($"styles: {what}");
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            s_time += 1 / 60.0;
            if (Game.World.IsPlaying && !s_told)
                ctx.Log($"styles: Link at {Game.Link.X}, {Game.Link.Y}, the view at {Game.Camera.X}, {Game.Camera.Y}");
            s_told = Game.World.IsPlaying;
        });
        foreach (string one in what.Split(','))
            Add(ctx, one);
    }

    // A round picture, `at` giving its color by the distance from its middle (0-1).
    private static ModImage Round(int size, Func<double, uint> at)
    {
        var px = new uint[size * size];
        for (int i = 0; i < px.Length; i++)
        {
            double x = (i % size + 0.5) * 2 / size - 1, y = (i / size + 0.5) * 2 / size - 1, d = Math.Sqrt(x * x + y * y);
            px[i] = d < 1 ? at(d) : 0;
        }
        return new ModImage(size, size, px);
    }

    private static uint Rgba(int r, int g, int b, double a) => (uint)(a * 255) << 24 | (uint)b << 16 | (uint)g << 8 | (uint)r;

    private static ModImage Glow(int size, int r, int g, int b) => Round(size, d => Rgba(r, g, b, Math.Pow(1 - d, 1.5)));

    // A puff of smoke, lumpy: four rounds in a square
    private static ModImage Puff()
    {
        const int size = 16;
        var px = new uint[size * size];
        (double X, double Y, double R)[] lumps = { (6, 9, 5), (10.5, 9.5, 4.5), (8.5, 5.5, 4.5), (8, 9, 6) };
        for (int i = 0; i < px.Length; i++)
        {
            double x = i % size + 0.5, y = i / size + 0.5, a = 0, light = 0;
            foreach (var l in lumps)
            {
                double d = Math.Sqrt((x - l.X) * (x - l.X) + (y - l.Y) * (y - l.Y)) / l.R;
                if (d < 1)
                    (a, light) = (Math.Max(a, Math.Min(1, (1 - d) * 2.2)), Math.Max(light, 1 - (y - l.Y + l.R) / (2 * l.R)));
            }
            int c = 170 + (int)(light * 75);
            px[i] = a > 0 ? Rgba(c, c, Math.Min(255, c + 6), a) : 0;
        }
        return new ModImage(size, size, px);
    }

    // Three leaves side by side (frames of 8 x 8)
    private static ModImage Leaves()
    {
        string[] shape = { "........", "....ab..", "..aabb..", ".aabbc..", ".abbcc..", ".bbcc...", "cb......", "........" };
        uint[][] colors = { new[] { 0xff4aa8f0u, 0xff2070d8u, 0xff104898u }, new[] { 0xff50d0f0u, 0xff28a0e0u, 0xff1468a0u }, new[] { 0xff3060e0u, 0xff2038b8u, 0xff101c70u } };
        var px = new uint[24 * 8];
        for (int f = 0; f < 3; f++)
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    if (shape[y][x] != '.')
                        px[y * 24 + f * 8 + x] = colors[f][shape[y][x] - 'a'];
        return new ModImage(24, 8, px, 8, 8);
    }

    private static (int X, int Y)[] Places()
    {
        int[] at = Game.Launch.Get("PSTYLESAT")?.Split(':').Select(int.Parse).ToArray() ?? Array.Empty<int>();
        return Enumerable.Range(0, at.Length / 2).Select(i => (at[i * 2], at[i * 2 + 1])).ToArray();
    }

    // Calls it in each frame of play with the middle of Link.
    private static void Each(Action<double, double> draw) => Game.Events.Frame.Ended.Subscribe(_ =>
    {
        if (Game.World.IsPlaying)
            draw(Game.Link.X + 8, Game.Link.Y + 12);
    });

    // One system at each of the places, else one that goes with Link.
    private static void Put(Func<ParticleSystem> make, double besideX, double besideY)
    {
        var places = Places();
        foreach (var (x, y) in places)
        {
            var s = make();
            (s.X, s.Y) = (x, y);
        }
        if (places.Length == 0)
        {
            var s = make();
            Each((x, y) => (s.X, s.Y) = (x + besideX, y + besideY));
        }
    }

    private static void Add(ModContext ctx, string what)
    {
        var g = Game.Graphics;
        switch (what)
        {
            case "plain":
            case "styled":
            {
                var cucco = Game.Sprites[SpriteId.Cucco].Pictures.Frame(0, 0, -1).Image;
                var turn = new PictureStyle { Angle = 720 };
                Each((x, y) =>
                {
                    int left = (int)x, top = (int)y;
                    if (what == "plain")
                    {
                        g.DrawWorld(cucco, 0, left - 30, top - 8);
                        g.DrawWorld(cucco, 0, left - 6, top - 10, 3, true);
                        g.DrawWorldInFront(cucco, 0, left + 3, top - 2, 2, false, true, true);
                        return;
                    }
                    g.DrawWorld(cucco, 0, left - 30, top - 8, turn);
                    g.DrawWorld(cucco, 0, left - 6, top - 10, new PictureStyle { Priority = 3, FlipX = true });
                    g.DrawWorld(cucco, 0, left + 3, top - 2, new PictureStyle { FlipY = true, Flash = true, InFront = true });
                });
                break;
            }
            case "card":
            {
                var cucco = Game.Sprites[SpriteId.Cucco].Pictures.Frame(0, 0, -1).Image;
                var fairy = Game.Sprites[SpriteId.Fairy].Pictures.Frame(0, 0, -1).Image;
                Each((x, y) =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        double at = x - 96 + i * 44;
                        g.DrawWorld(cucco, 0, at, y - 84, new PictureStyle { Opacity = 1 - i * 0.2 });
                        g.DrawWorld(cucco, 0, at, y - 56, new PictureStyle { Angle = i * 45 });
                        g.DrawWorld(cucco, 0, at, y - 28, new PictureStyle { Scale = 0.5 + i * 0.4, PivotY = 16 });
                        g.DrawWorld(fairy, 0, at, y + 20, new PictureStyle { Adds = true, Scale = 1.5, Tint = new[] { 0xffffffffu, 0xff4040ffu, 0xff40ff40u, 0xffff4040u, 0xff40ffffu }[i] });
                    }
                });
                break;
            }
            case "ghosts":
            {
                var poe = Game.Sprites[SpriteId.Poe].Pictures;
                Each((x, y) =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        double t = s_time * 1.3 + i * 2.1;
                        var image = poe.Frame((int)(s_time * 6) % 2, 0, -1).Image;
                        g.DrawWorld(image, 0, x - 80 + i * 64 + 8 * Math.Sin(t), y - 62 + 10 * Math.Cos(t * 1.7) + (i == 1 ? -12 : 0), new PictureStyle
                        {
                            Opacity = 0.55 + 0.15 * Math.Sin(t * 2), Scale = i == 1 ? 3 : 1.5, Angle = 12 * Math.Sin(t * 1.4), Priority = 3,
                        });
                    }
                });
                break;
            }
            case "over":
            {
                var sheet = new ModImage(32, 32, Enumerable.Repeat(0xffff40ffu, 32 * 32).ToArray());
                Each((_, _) =>
                {
                    for (int i = 0; i < 2; i++)
                        g.DrawScreen(sheet, 0, i == 0 ? -160 : 128, 0, new PictureStyle { Opacity = double.Parse(Game.Launch.Get("PSTYLESO") ?? "0.5", System.Globalization.CultureInfo.InvariantCulture), ScaleX = 9, ScaleY = 8, PivotX = 0, PivotY = 0, Priority = i == 0 ? 1 : 3 });
                });
                break;
            }
            case "front":
            {
                var ball = Round(24, _ => 0xff4060ff);
                Each((x, y) =>
                {
                    g.DrawWorld(ball, 0, x - 24, y - 16, new PictureStyle { Opacity = 0.6 });
                    g.DrawWorld(ball, 0, x, y - 8, new PictureStyle { Opacity = 0.6, InFront = true });
                });
                break;
            }
            case "smoke":
            {
                var puff = Puff();
                Put(() =>
                {
                    var s = g.AddParticles(puff);
                    (s.Rate, s.Life, s.Speed, s.Spread, s.Width) = (7, 3.2, 14, 24, 4);
                    (s.PullX, s.PullY, s.Drag, s.AnyAngle, s.Spin) = (5, -2, 0.2, true, 25);
                    (s.StartOpacity, s.EndOpacity, s.StartScale, s.EndScale, s.Priority) = (0.75, 0, 0.45, 2.1, 3);
                    return s;
                }, 0, -24);
                break;
            }
            case "sparks":
            {
                var spark = Round(3, _ => 0xffffffff);
                var glow = Glow(96, 255, 130, 40);
                Put(() =>
                {
                    var s = g.AddParticles(spark);
                    (s.Rate, s.Life, s.Speed, s.Spread, s.Width) = (26, 1.1, 34, 50, 8);
                    (s.PullY, s.Drag, s.Adds, s.StartTint, s.EndTint, s.EndScale, s.Priority) = (-14, 0.8, true, 0xff60d0ff, 0xff1030ff, 0.4, 3);
                    s.Moving = p => p.SpeedX += Math.Sin((p.Age + p.Luck) * 9) * 1.6;
                    Game.Events.Frame.Ended.Subscribe(_ =>
                    {
                        if (Game.World.IsPlaying)
                            g.DrawWorld(glow, 0, s.X - 48, s.Y - 48, new PictureStyle { Adds = true, Opacity = 0.5 + 0.07 * Math.Sin(s_time * 11) + 0.05 * Math.Sin(s_time * 17.3), Priority = 3 });
                    });
                    return s;
                }, 28, 0);
                break;
            }
            case "magic":
            {
                var star = Glow(9, 255, 255, 255);
                var s = g.AddParticles(star);
                (s.Rate, s.Life, s.Speed, s.LifeVaries, s.Adds, s.InFront, s.Priority) = (70, 0.9, 0, 0.1, true, true, 3);
                (s.StartTint, s.EndTint, s.StartScale, s.EndScale) = (0xffffe080, 0xffff30a0, 1.4, 0.3);
                s.Appearing = p =>
                {
                    double turn = s_time * 4 + (p.Luck < 0.5 ? 0 : Math.PI);
                    (p.X, p.Y) = (s.X + Math.Cos(turn) * 22, s.Y + Math.Sin(turn) * 9);
                    p.SpeedY = -22;
                };
                Each((x, y) => (s.X, s.Y) = (x, y + 4));
                break;
            }
            case "leaves":
            {
                var s = g.AddParticles(Leaves());
                (s.Rate, s.Life, s.Speed, s.Spread, s.Direction, s.Width, s.Height) = (9, 6, 34, 30, 25, 460, 260);
                (s.AnyAngle, s.Spin, s.StartOpacity, s.EndOpacity, s.Priority, s.EndScale) = (true, 140, 1, 0, 3, 0.8);
                s.Moving = p =>
                {
                    p.SpeedX += Math.Cos((p.Age + p.Luck * 6) * 2.4) * 0.9;
                    p.SpeedY += Math.Sin((p.Age + p.Luck * 6) * 2.4) * 0.9;
                };
                Each((x, y) => (s.X, s.Y) = (x - 40, y - 40));
                break;
            }
            case "dust":
            {
                var s = g.AddParticles(Puff());
                (s.Life, s.Speed, s.PullY, s.Drag, s.AnyAngle, s.StartTint, s.EndTint) = (0.6, 14, -8, 2, true, 0xff80b0d0, 0xff80b0d0);
                (s.StartOpacity, s.StartScale, s.EndScale, s.Width) = (0.7, 0.3, 0.8, 6);
                int step = 0;
                double lastX = 0, lastY = 0;
                Each((x, y) =>
                {
                    if ((x != lastX || y != lastY) && ++step % 6 == 0)
                        s.Emit(2, x, y + 11);
                    (lastX, lastY) = (x, y);
                });
                break;
            }
            case "many":
            {
                var s = g.AddParticles(Puff());
                int n = int.Parse(Game.Launch.Get("PSTYLESN") ?? "1000");
                (s.Max, s.Rate, s.Life, s.Width, s.Height, s.AnyAngle, s.Spin, s.StartOpacity, s.EndOpacity) = (n, n, 2, 380, 220, true, 60, 0.5, 0.5);
                Each((x, y) => (s.X, s.Y) = (x, y));
                break;
            }
            case "throw":
            {
                var s = g.AddParticles(Puff());
                s.Rate = 5;
                s.Moving = p => throw new InvalidOperationException("on purpose");
                break;
            }
            default: ctx.LogError($"styles: {what}?"); break;
        }
    }
}
