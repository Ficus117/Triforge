using System;
using System.Collections.Generic;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>How a sprite that finds its way gets on (<see cref="Sprite.WalkTo(int, int, int, int, Func{int, int, bool})"/>).</summary>
public enum WalkState
{
    /// <summary>On its way.</summary>
    Walking,
    /// <summary>It is there.</summary>
    Arrived,
    /// <summary>There is no way: it is as near as it can go, and looks again now and then.</summary>
    NoWay,
}

/// <summary>A way from one place to another, around what stops a sprite (<see cref="Sprite.FindWay"/>, <see cref="WorldRegistry.FindWay"/>).</summary>
/// <param name="Points">Its corners in order, each a sprite's place in world pixels (the top left of its 16 x 16 body), the last its end; the start is left out.</param>
/// <param name="Arrives">It ends where it was asked to; false: there is no way there, and it ends as near as it can.</param>
/// <param name="Length">How long it is, in pixels.</param>
public sealed record Way(IReadOnlyList<(int X, int Y)> Points, bool Arrives, int Length)
{
    internal static Way From(int x, int y, List<int> found, bool arrives)
    {
        var points = new (int X, int Y)[found.Count / 2];
        double length = 0;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = (found[i * 2], found[i * 2 + 1]);
            length += Math.Sqrt(Math.Pow(points[i].X - x, 2) + Math.Pow(points[i].Y - y, 2));
            (x, y) = points[i];
        }
        return new Way(points, arrives, (int)Math.Round(length));
    }
}

public abstract partial class Sprite
{
    // ---- Its body ----

    private Box? _body;

    /// <summary>
    /// Its body for touching, of any size: a box from its place (0, 0: the top left of its 16 x 16 body, <see cref="Actor.X"/> and
    /// <see cref="Actor.Y"/>), raised with its height. Link's weapons, his touch, thrown things and the mods' own checks all go by it. Null
    /// (default): its type's (<see cref="CreatureType.Body"/>), else the game's (<see cref="HitBoxShape"/>). <see cref="HitBox"/> is the box
    /// in the world now. It grows with <see cref="Actor.Scale"/>, around its feet. Walls do not go by it: see <see cref="WallProbes"/>.
    /// </summary>
    public Box? Body
    {
        get => _body;
        set
        {
            _body = CheckedBody(value);
            InstallBodies();
        }
    }

    /// <summary>The body it has: its own, else its type's; null: the game's hit box.</summary>
    public Box? ActiveBody => _body ?? (Type as CreatureType)?.Body ?? CheckedBody((Type as ModActorType)?.ModType.Body);

    internal static Box? CheckedBody(Box? body) => body is { } b && (b.Width < 1 || b.Height < 1)
        ? throw new ArgumentException("a body is one pixel wide and high at least")
        : body;

    internal static void InstallBodies() => ModHost.Enemies.SpriteBody ??= k =>
    {
        if (ActorTable.At(k) is not { ActiveBody: { } b } s)
            return null;
        if (s.IsScaled)
        {
            double by = s.ActiveScale;
            b = new Box(8 + (int)Math.Round((b.X - 8) * by), 16 + (int)Math.Round((b.Y - 16) * by),
                Math.Max(1, (int)Math.Round(b.Width * by)), Math.Max(1, (int)Math.Round(b.Height * by)));
        }
        return new ZeldaGame.Sprite.SpriteHitBox.Own(b.X, b.Y, b.Width, b.Height);
    };

    // ---- Finding its way ----

    /// <summary>
    /// Its speed set along a way to a place, around walls, pits and water: to call each frame, then <see cref="Step"/>. It keeps its way from
    /// one frame to the next, looks for another when the place moves or something holds it up, and goes straight when nothing is between.
    /// </summary>
    /// <param name="x">The place, world pixels, as its own <see cref="Actor.X"/> would be there.</param>
    /// <param name="y">The place, as its own Y.</param>
    /// <param name="speed">1/16 pixel per frame.</param>
    /// <param name="reach">How far from itself it looks for a way, in pixels each side (64 to 1024).</param>
    /// <param name="avoid">Places it keeps out of though nothing stops it there (the light, a trap): told a world pixel, where the middle of its body
    /// would be, true keeps it out. Asked often: something quick, that says the same for the same moment of the game.</param>
    public WalkState SteerTo(int x, int y, int speed, int reach = 512, Func<int, int, bool> avoid = null) =>
        (WalkState)ExtWalk.Steer(Slot, x, y, speed, reach, avoid);

    /// <summary>The same to another thing, its body on it: Link, an actor, a place.</summary>
    public WalkState SteerTo(IPlaced target, int speed, int reach = 512, Func<int, int, bool> avoid = null)
    {
        var (x, y) = PlaceOn(target);
        return SteerTo(x, y, speed, reach, avoid);
    }

    /// <summary>
    /// Walks to a place by a way of its own, around walls, pits and water: to call each frame. <see cref="SteerTo(int, int, int, int, Func{int, int, bool})"/>, a
    /// step, and it faces the way it goes.
    /// <code>
    /// Game.Enemies[EnemyId.Octorok].Behavior = Behavior.From(a =&gt;
    /// {
    ///     a.RunOriginal(move: false);   // (its look and its rocks, on our way)
    ///     ((Sprite)a).WalkTo(Game.Link, 14);
    /// });
    /// </code>
    /// </summary>
    /// <param name="x">The place, world pixels, as its own <see cref="Actor.X"/> would be there.</param>
    /// <param name="y">The place, as its own Y.</param>
    /// <param name="speed">1/16 pixel per frame.</param>
    /// <param name="reach">How far from itself it looks for a way, in pixels each side (64 to 1024).</param>
    /// <param name="avoid">Places it keeps out of (as <see cref="SteerTo(int, int, int, int, Func{int, int, bool})"/>).</param>
    public WalkState WalkTo(int x, int y, int speed, int reach = 512, Func<int, int, bool> avoid = null)
    {
        var state = SteerTo(x, y, speed, reach, avoid);
        FaceMovement();
        Step();
        return state;
    }

    /// <summary>The same to another thing: Link, an actor, a place. It goes on following one that moves.</summary>
    public WalkState WalkTo(IPlaced target, int speed, int reach = 512, Func<int, int, bool> avoid = null)
    {
        var (x, y) = PlaceOn(target);
        return WalkTo(x, y, speed, reach, avoid);
    }

    /// <summary>
    /// The way it could walk to a place, without going: to know whether it can get there and how long it is, or to follow by the mod's own
    /// means. A search takes a moment of the frame when the way is long: not each frame for many sprites.
    /// </summary>
    public Way FindWay(int x, int y, int reach = 512, Func<int, int, bool> avoid = null)
    {
        var walker = WalkMap.Of(Slot);
        walker.Avoids = avoid;
        var found = new List<int>();
        bool arrives = WalkMap.Find(walker, X, Y, x, y, reach, found);
        return Way.From(X, Y, found, arrives);
    }

    /// <summary>The corners still ahead of it on the way it follows (<see cref="WalkTo(int, int, int, int, Func{int, int, bool})"/>), to show it or to look ahead; none when it follows none.</summary>
    public IReadOnlyList<(int X, int Y)> WayAhead
    {
        get
        {
            var ahead = ExtWalk.Ahead(Slot);
            var points = new (int, int)[ahead.Length / 2];
            for (int i = 0; i < points.Length; i++)
                points[i] = (ahead[i * 2], ahead[i * 2 + 1]);
            return points;
        }
    }

    // Where it would be with the middle of its feet's 16 x 16 on the other's (Link's body starts 8 pixels under his place).
    private static (int X, int Y) PlaceOn(IPlaced target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target is PlayerCharacter ? (target.X, target.Y + 8) : (target.X, target.Y);
    }
}
