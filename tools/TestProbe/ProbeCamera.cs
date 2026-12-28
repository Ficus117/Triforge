using System;
using System.Globalization;
using System.Linq;
using Triforge.Api;

namespace Probe;

/// <summary>
/// PCAMERA=what@frame[;what@frame...]: a mod's camera (Game.Camera), at frames of play.
///   zoom:Z[:FRAMES]      nearer (to 8) or farther away (to 0.5)
///   on:X:Y, followed     the zoom looks at a point so far from Link; at what the camera follows
///   shots                a way through places round Link and back to him, its zoom changing
///   scene                the same in a cutscene
///   ahead, middle, throws, own   Link followed a mod's own way: ahead of him, by a fixed point, one that throws; the game's own
///   pan:X:Y, follow      the camera led to a point so far from Link, and back
///   save, load           a state
/// A mark is drawn on Link at the window's size (Game.World.PointOn). PCAMERALOG=N: every N frames, the zoom, what shows, Link's
/// place on the screen, the sprites awake.
/// </summary>
internal static class ProbeCamera
{
    private static int s_frame;

    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PCAMERA") is not { } script)
            return;
        int every = int.TryParse(Game.Launch.Get("PCAMERALOG"), out int n) ? n : 0;
        var steps = script.Split(';').Select(s => s.Split('@')).Select(s => (What: s[0].Split(':'), At: int.Parse(s[1]))).ToArray();
        static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        static CameraShot[] Shots()
        {
            var (x, y) = (Game.Link.X + 8, Game.Link.Y + 12);
            return [new(x + 220, y - 40, 60, 0.6), new(x + 60, y - 160, 60), new(x + 60, y - 160, 30, 2), CameraShot.OnLink(60, 1)];
        }
        Microsoft.Xna.Framework.Vector2 shown = default;
        Game.Ui.Hud.Add(p =>
        {
            shown = Game.World.PointOn(p, Game.Link.X + 8, Game.Link.Y + 12);
            float r = 9 * p.GameScale * Game.Camera.ShownZoom;
            p.Frame(new((int)(shown.X - r), (int)(shown.Y - r), (int)(2 * r), (int)(2 * r)), Microsoft.Xna.Framework.Color.Magenta, 2);
        });
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (s_frame == 0 && !Game.World.IsPlaying) return;
            s_frame++;
            foreach (var (what, at) in steps)
            {
                if (at != s_frame) continue;
                switch (what[0])
                {
                    case "zoom": Game.Camera.ZoomTo(D(what[1]), what.Length > 2 ? int.Parse(what[2]) : 30); break;
                    case "on": Game.Camera.ZoomOn(Game.Link.X + int.Parse(what[1]), Game.Link.Y + int.Parse(what[2])); break;
                    case "followed": Game.Camera.ZoomOnFollowed(); break;
                    case "shots": Game.Camera.Play(Shots()); break;
                    case "scene": new Cutscene().Camera(Shots()).Zoom(1.5, 20).Wait(20).Zoom(1, 20).Start(); break;
                    case "ahead": Game.Camera.FollowWith(() => Game.Link.Facing switch
                    {
                        Facing.Up => (Game.Link.X + 8, Game.Link.Y - 36), Facing.Down => (Game.Link.X + 8, Game.Link.Y + 60),
                        Facing.Left => (Game.Link.X - 56, Game.Link.Y + 12), _ => (Game.Link.X + 72, Game.Link.Y + 12),
                    }, 2); break;
                    case "middle": var fixedAt = (Game.Link.X + 8, Game.Link.Y + 12); Game.Camera.FollowWith(() => fixedAt); break;
                    case "throws": Game.Camera.FollowWith(() => throw new InvalidOperationException("on purpose")); break;
                    case "own": Game.Camera.FollowWith(null); break;
                    case "pan": Game.Camera.PanTo(Game.Link.X + int.Parse(what[1]), Game.Link.Y + int.Parse(what[2])); break;
                    case "follow": Game.Camera.Follow(); break;
                    case "save": ProbeStates.Save(); break;
                    case "load": ProbeStates.Load(); break;
                    default: throw new ArgumentException(what[0]);
                }
                Tell(string.Join(':', what));
            }
            if (every > 0 && s_frame % every == 0)
                Tell("");
        });

        void Tell(string what) => ctx.Log($"camera: {s_frame} {what} zoom {Game.Camera.Zoom:0.00} shown {Game.Camera.ShownZoom:0.00} least {Game.Camera.FarthestZoom:0.00} view {Game.World.View} Link {Game.Link.X},{Game.Link.Y} on the screen {shown.X:0},{shown.Y:0} sprites {Game.Actors.Sprites.Count()} {(Game.World.IsIndoors ? $"room {(int?)Game.World.Room:X}" : $"area {Triforge.ZeldaGame.Ram.overworld_area_index:X}")}");
    }
}
