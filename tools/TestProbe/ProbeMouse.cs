using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Probe;

/// <summary>
/// PMOUSE=FROM-TO: the mouse over the game (TF_MOUSE moves it). Its right button held, Link walks toward it; a blue square stands where it points in the world and a white one
/// where it points in the picture (they are one on the other, under the mouse). Recorded between these frames of the game, then played again with the mouse elsewhere: Link and the mouse have to
/// go the same way.
/// </summary>
internal static class ProbeMouse
{
    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PMOUSE") is not { Length: > 0 } span)
            return;
        int[] at = span.Split('-').Select(int.Parse).ToArray();
        ModImage Square(int size, uint color) => new(size, size, Enumerable.Repeat(color, size * size).ToArray());
        ModImage world = Square(6, 0xFFFF6020), picture = Square(2, 0xFFFFFFFF);
        List<(int, int, int, int, bool, int)> recorded = new(), played = null;
        int frames = 0, clicks = 0, wheel = 0;
        ReplayRecord record = null;
        Game.Mouse.ShowsPointer = true;
        Game.Events.Input.Read.Subscribe(a =>
        {
            if (Game.Mouse.Right.IsHeld)
                a.Held |= Game.Mouse.WayFrom(Game.Link);
            if (Game.Mouse.Left.IsPressed) clicks++;
            wheel += Game.Mouse.Wheel;
        });
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            frames++;
            var m = Game.Mouse;
            Game.Graphics.DrawWorldInFront(world, 0, m.X - 2, m.Y - 2);
            Game.Graphics.DrawHud(picture, 0, (int)m.PictureX, (int)m.PictureY);
            var now = (Game.Link.X, Game.Link.Y, m.X, m.Y, m.Right.IsHeld, m.Wheel);
            if (played != null) { if (played.Count < recorded.Count) played.Add(now); }
            else if (frames > at[0] && frames <= at[1]) recorded.Add(now);
            if (frames == at[0]) Game.Replay.Record();
            if (frames == at[1])
            {
                record = Game.Replay.StopRecording();
                string file = record.Save("mouse.tfreplay");
                ctx.Log($"mouse: recorded {record.Frames} frames, {new System.IO.FileInfo(file).Length} bytes, clicks {clicks}, wheel {wheel}");
                var why = Game.Replay.Play(ReplayRecord.Load(file));
                played = new();
                ctx.Log($"mouse: played again: {(why.Count == 0 ? "yes" : string.Join(" ", why))}");
            }
            if (played != null && played.Count == recorded.Count && record != null)
            {
                int other = Enumerable.Range(0, played.Count).FirstOrDefault(i => played[i] != recorded[i], -1);
                ctx.Log(other < 0 ? $"mouse: OK, the same {played.Count} frames, Link from {recorded[0].Item1},{recorded[0].Item2} to {recorded[^1].Item1},{recorded[^1].Item2}"
                    : $"mouse: DIFFERENT at frame {other}: {recorded[other]} then {played[other]}");
                record = null;
            }
            if (frames % 60 == 0)
                ctx.Log($"mouse: frame {frames}, over {m.IsOver}, world {m.X},{m.Y}, picture {m.PictureX:0.0},{m.PictureY:0.0}, Link {Game.Link.Center}, facing {m.FacingFrom(Game.Link)}, way {m.WayFrom(Game.Link)}, angle {m.AngleFrom(Game.Link):0.00}");
        });
    }
}
