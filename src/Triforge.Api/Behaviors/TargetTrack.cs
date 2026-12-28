using System;

namespace Triforge.Api;

/// <summary>
/// How something moves, seen from its places of the last frames: where it will be when a shot gets there. For a mod's own shooters;
/// the ready ones have it (<see cref="Behaviors.ShootAhead"/>, <see cref="Fighter.Ahead"/>).
/// </summary>
public sealed class TargetTrack
{
    private const int kFrames = 8;
    private readonly int[] _x = new int[kFrames + 1], _y = new int[kFrames + 1];
    private int _at, _known;
    private IPlaced _of;

    /// <summary>To call each frame: where the target is now. Another target, or one that jumped elsewhere, starts it again.</summary>
    public void Follow(IPlaced target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!Equals(target, _of) || _known > 0 && Math.Abs(target.X - _x[_at]) + Math.Abs(target.Y - _y[_at]) > 32)
            (_of, _known) = (target, 0);
        _at = (_at + 1) % _x.Length;
        (_x[_at], _y[_at]) = (target.X, target.Y);
        _known = Math.Min(_known + 1, _x.Length);
    }

    /// <summary>Its speed over the last frames, in pixels a frame.</summary>
    public (double X, double Y) Speed
    {
        get
        {
            if (_known < 2)
                return (0, 0);
            int first = (_at + _x.Length - (_known - 1)) % _x.Length;
            return ((_x[_at] - _x[first]) / (double)(_known - 1), (_y[_at] - _y[first]) / (double)(_known - 1));
        }
    }

    /// <summary>Where to aim from a place, for a shot of that speed (1/16 pixel a frame) to meet the target; <paramref name="skill"/>: 1 right there, 0 where it is now.</summary>
    public (int X, int Y) Ahead(IPlaced from, IPlaced target, int speed, double skill = 1)
    {
        var (vx, vy) = Speed;
        double x = target.X, y = target.Y;
        // (each time from where it was thought to be: three times is close enough)
        for (int i = 0; i < 3; i++)
        {
            double dx = x - from.X, dy = y - from.Y, frames = Math.Min(Math.Sqrt(dx * dx + dy * dy) * 16 / Math.Max(1, speed), 120);
            (x, y) = (target.X + vx * frames * skill, target.Y + vy * frames * skill);
        }
        return ((int)Math.Round(x), (int)Math.Round(y));
    }
}
