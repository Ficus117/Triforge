using System;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// One strategy of a <see cref="Squad"/>: a ready one (<see cref="Tactics"/>), one made of a behavior or a function (<see cref="From(IBehavior)"/>), or
/// a mod's own class.
/// <code>
/// // Waits behind a wall until Link has his back turned, then runs at him
/// class Sneak : Tactic
/// {
///     public override bool Fits(Fighter me) =&gt; me.Distance &lt; 160;
///     public override void Update(Fighter me)
///     {
///         if (Game.Link.FacingToward(me.Sprite) == Game.Link.Facing)
///             me.Stand();
///         else
///             me.GoTo(me.Target, 24);
///     }
/// }
/// </code>
/// </summary>
public abstract class Tactic
{
    private Func<Fighter, bool> _when;

    /// <summary>It suits a member now, by the strategy's own rules (the mod's are in <see cref="When"/>).</summary>
    public virtual bool Fits(Fighter me) => true;

    /// <summary>A member takes it up.</summary>
    public virtual void Start(Fighter me) { }
    /// <summary>One frame of a member at it: move it, shoot, call.</summary>
    public abstract void Update(Fighter me);
    /// <summary>A member leaves it, or is gone.</summary>
    public virtual void Stop(Fighter me) { }

    /// <summary>True (default): the game's own code of the sprite runs first, kept in place: its look, its attacks, its hurts. False: only <see cref="Update"/> runs.</summary>
    public virtual bool GameLook => true;

    /// <summary>Only for the members, and at the times, this says yes to. Said again, both must.</summary>
    public Tactic When(Func<Fighter, bool> test)
    {
        ArgumentNullException.ThrowIfNull(test);
        var before = _when;
        _when = before == null ? test : me => before(me) && test(me);
        return this;
    }

    /// <summary>No more than so many members at it at a time (0: any number).</summary>
    public Tactic Most(int members)
    {
        AtMost = members;
        return this;
    }

    /// <summary>One that takes it up stays at it <paramref name="least"/> frames at least while it suits, and <paramref name="most"/> at most (0: as long as it suits).</summary>
    public Tactic For(int least, int most = 0)
    {
        (Least, Longest) = (least, most);
        return this;
    }

    /// <summary>One whose time at it is over does not take it up again for so many frames: they take turns.</summary>
    public Tactic Rest(int frames)
    {
        Resting = frames;
        return this;
    }

    /// <summary>The most members at it at a time, 0: any number.</summary>
    public int AtMost { get; private set; }
    /// <summary>The frames one stays at it at least.</summary>
    public int Least { get; private set; }
    /// <summary>The frames one stays at it at most, 0: no end.</summary>
    public int Longest { get; private set; }
    /// <summary>The frames one rests from it.</summary>
    public int Resting { get; private set; }

    /// <summary>It suits a member now: the strategy's rules and the mod's.</summary>
    public bool Suits(Fighter me) => Fits(me) && (_when == null || _when(me));

    /// <summary>A strategy that is any behavior: the ready ones (<see cref="Behaviors"/>), a <see cref="StateBehavior"/>, a mod's own. <see cref="Behaviors.Original"/>: the game's own way.</summary>
    public static Tactic From(IBehavior behavior) => new BehaviorTactic(behavior ?? throw new ArgumentNullException(nameof(behavior)));

    /// <summary>A strategy from one function, run each frame after the game's look.</summary>
    public static Tactic From(Action<Fighter> update) => new FuncTactic(update ?? throw new ArgumentNullException(nameof(update)));

    private sealed class BehaviorTactic : Tactic
    {
        private readonly IBehavior _behavior;
        public BehaviorTactic(IBehavior behavior) => _behavior = behavior;
        public override bool GameLook => false;
        public override void Start(Fighter me) => _behavior.Start(me.Sprite);
        public override void Update(Fighter me) => _behavior.Update(me.Sprite);
        public override void Stop(Fighter me) => _behavior.Stop(me.Sprite);
    }

    private sealed class FuncTactic : Tactic
    {
        private readonly Action<Fighter> _update;
        public FuncTactic(Action<Fighter> update) => _update = update;
        public override void Update(Fighter me) => _update(me);
    }
}

/// <summary>
/// Ready strategies for a <see cref="Squad"/>, for any creature. Speeds in 1/16 pixel per frame, distances in pixels. Each call makes a new
/// one: the members at it share its places and its room.
/// </summary>
public static partial class Tactics
{
    // The 64 ways around, 0 right and on toward down, in 1024ths.
    private static readonly (int X, int Y)[] kWays = Enumerable.Range(0, 64)
        .Select(i => ((int)Math.Round(Math.Cos(i * Math.PI / 32) * 1024), (int)Math.Round(Math.Sin(i * Math.PI / 32) * 1024))).ToArray();

    internal static (int X, int Y) Way(int way) => kWays[way & 63];

    private static (int X, int Y) Around(IPlaced middle, int way, int distance)
    {
        var (x, y) = kWays[way & 63];
        return (middle.X + x * distance / 1024, FootY(middle) + y * distance / 1024);
    }

    private static int FootY(IPlaced p) => p is PlayerCharacter ? p.Y + 8 : p.Y;

    // The way (of the 64) from one place to another
    private static int WayOf(int dx, int dy)
    {
        int best = 0, most = int.MinValue;
        for (int i = 0; i < 64; i++)
            if (kWays[i].X * dx + kWays[i].Y * dy is var along && along > most)
                (best, most) = (i, along);
        return best;
    }

    private static int WayFrom(IPlaced middle, Sprite s) => WayOf(s.X - middle.X, s.Y - FootY(middle));

    /// <summary>Straight in: goes at its target by the shortest way.</summary>
    public static Tactic Rush(int speed) => Tactic.From(me =>
    {
        if (me.Distance <= 8 && me.Sprite.Floor == me.Target.Floor)
            me.Stand();   // (it touches it: no need to stand in it)
        else
            me.GoTo(me.Target, speed);
    });

    /// <summary>
    /// Goes around its target, out of its reach, to its back (a second one to its left, a third to its right), then runs in at
    /// <paramref name="strike"/>. Done once it has struck.
    /// </summary>
    public static Tactic Flank(int speed, int distance = 48, int strike = 28) => new FlankTactic(speed, distance, strike);

    /// <summary>
    /// Holds its target in a ring with the others at it, spread evenly around, each at the place nearest to it. <paramref name="turn"/>: the ring
    /// turns, that many 64ths of a turn each second (below 0 the other way).
    /// </summary>
    public static Tactic Surround(int speed, int distance = 56, int turn = 0) => new SurroundTactic(speed, distance, turn);

    /// <summary>
    /// Stays between two distances from its target, where it sees it: the archers and the magicians.
    /// </summary>
    /// <param name="min">Nearer than this, it backs off.</param>
    /// <param name="max">Farther than this, it comes nearer.</param>
    /// <param name="speed">How fast it walks.</param>
    /// <param name="shoot">What it does each frame it sees its target: <see cref="Behaviors.ShootAhead"/>... Null: only what the game has it do.</param>
    /// <param name="inLine">It stands right above, below or beside its target, for the game's shots that fly straight.</param>
    public static Tactic KeepBack(int min, int max, int speed, IBehavior shoot = null, bool inLine = false) => new BackTactic(min, max, speed, shoot, inLine);

    /// <summary>Runs from its target, to where it is farthest or out of sight, until it is <paramref name="until"/> pixels away; then it stands and watches.</summary>
    public static Tactic Retreat(int speed, int until = 160) => new RetreatTactic(speed, until);

    /// <summary>
    /// Stands between its target and another: a boss, a magician, a chest. <paramref name="whom"/>: whom it guards (null result: it stays where it is).
    /// </summary>
    public static Tactic Guard(int speed, Func<Fighter, IPlaced> whom, int distance = 24)
    {
        ArgumentNullException.ThrowIfNull(whom);
        return Tactic.From(me =>
        {
            if (whom(me) is not { } guarded)
            {
                me.Stand();
                return;
            }
            int way = WayOf(me.Target.X - guarded.X, FootY(me.Target) - FootY(guarded));
            // (side by side when several guard)
            var (place, count) = me.Among();
            var (x, y) = Around(guarded, way + (2 * place - count + 1) * 4, distance);
            if (me.Sprite.DistanceTo(x, y) <= 3)
                me.Stand();
            else
                me.GoTo(x, y, speed);
            me.Face();
        });
    }

    /// <summary>Goes where its target cannot see it, within <paramref name="within"/> pixels of where it is, and waits there; the next strategy may take over when the target comes near (<see cref="Tactic.When"/>).</summary>
    public static Tactic Hide(int speed, int within = 128) => new HideTactic(speed, within);

    // ---- the ready ones ----

    private sealed class Spot
    {
        public int X, Y, Age, Step;
        public bool Has;
    }

    private sealed class FlankTactic : Tactic
    {
        private readonly int _speed, _distance, _strike;
        public FlankTactic(int speed, int distance, int strike) => (_speed, _distance, _strike) = (speed, distance, strike);

        public override void Update(Fighter me)
        {
            var d = me.Data<Spot>();
            if (d.Step > 0)   // running in
            {
                me.GoTo(me.Target, _strike);
                if (++d.Step > 70 || d.Step > 8 && me.Distance < 10)
                    me.Leave();
                return;
            }
            // its back is the other way from the one it faces (one that faces no way: the side away from the others)
            int ahead = me.Target is Actor a ? a.Facing switch { Facing.Right => 0, Facing.Down => 16, Facing.Left => 32, _ => 48 } : WayFrom(me.Target, me.Sprite) + 32;
            var (place, _) = me.Among();
            int way = ahead + 32 + (place % 3) switch { 0 => 0, 1 => 14, _ => -14 };
            var (x, y) = Around(me.Target, way, _distance);
            for (int nearer = _distance; nearer > 16 && !me.Sprite.CanStandAt(x, y); nearer -= 8)
                (x, y) = Around(me.Target, way, nearer);
            var state = me.GoTo(x, y, _speed, _distance * 3 / 4);
            int side = WayFrom(me.Target, me.Sprite) - ahead & 63;
            bool behind = side is >= 16 and <= 48 && me.Distance <= _distance + 16;
            if (state == WalkState.Arrived || behind && me.Sprite.DistanceTo(x, y) < 12 || state == WalkState.NoWay && ++d.Age > 30)
                d.Step = 1;
        }
    }

    private sealed class SurroundTactic : Tactic
    {
        private readonly int _speed, _distance, _turn;
        public SurroundTactic(int speed, int distance, int turn) => (_speed, _distance, _turn) = (speed, distance, turn);

        public override void Update(Fighter me)
        {
            // those at it, in the order they stand around the target from the widest gap on: evenly spread, each near where it is
            var ring = me.Squad.Members.Where(f => f.IsCurrent && f.Tactic == this && Equals(f.Target, me.Target))
                .Select(f => (Who: f, Way: WayFrom(me.Target, f.Sprite))).OrderBy(f => f.Way).ThenBy(f => f.Who.Sprite.Slot).ToList();
            int n = ring.Count, first = 0, widest = -1;
            for (int i = 0; i < n; i++)
            {
                int gap = i == 0 ? ring[0].Way + 64 - ring[n - 1].Way : ring[i].Way - ring[i - 1].Way;
                if (gap > widest)
                    (first, widest) = (i, gap);
            }
            int place = 0, off = 0;
            for (int i = 0; i < n; i++)
            {
                var f = ring[(first + i) % n];
                off += (f.Way - ring[first].Way & 63) - i * 64 / n;
                if (f.Who == me)
                    place = i;
            }
            int way = ring[first].Way + (n == 0 ? 0 : (int)Math.Round(off / (double)n)) + place * 64 / Math.Max(1, n);
            if (_turn != 0)
                way += Math.Sign(_turn) * Math.Max(2, Math.Abs(_turn) / 2);
            var (x, y) = Around(me.Target, way, _distance);
            for (int nearer = _distance - 8; nearer >= 24 && !me.Sprite.CanStandAt(x, y); nearer -= 8)
                (x, y) = Around(me.Target, way, nearer);
            if (me.Sprite.DistanceTo(x, y) <= 4)
                me.Stand();
            else
                me.GoTo(x, y, _turn == 0 ? _speed : Math.Max(1, Math.Min(_speed, Math.Abs(_turn) * _distance * 16 / 611 + 4)), _distance * 2 / 3);
            me.Face();
        }
    }

    private sealed class BackTactic : Tactic
    {
        private readonly int _min, _max, _speed;
        private readonly IBehavior _shoot;
        private readonly bool _inLine;

        public BackTactic(int min, int max, int speed, IBehavior shoot, bool inLine) =>
            (_min, _max, _speed, _shoot, _inLine) = (min, Math.Max(min + 8, max), speed, shoot, inLine);

        public override void Start(Fighter me) => _shoot?.Start(me.Sprite);
        public override void Stop(Fighter me) => _shoot?.Stop(me.Sprite);

        public override void Update(Fighter me)
        {
            var d = me.Data<Spot>();
            bool sees = me.CanSeeTarget;
            d.Age--;
            if (Good(me, me.Sprite.X, me.Sprite.Y) && sees && (!d.Has || me.Sprite.DistanceTo(d.X, d.Y) <= 8 || !_inLine))
            {
                d.Has = false;
                me.Stand();
            }
            else
            {
                if (!d.Has || d.Age <= 0)
                    Pick(me, d);
                if (d.Has)
                    me.GoTo(d.X, d.Y, _speed, Math.Min(_min * 3 / 4, 48));
                else
                    me.Stand();   // (nowhere better)
                me.Face();
            }
            if (sees)
                _shoot?.Update(me.Sprite);
        }

        private bool Good(Fighter me, int x, int y)
        {
            int dx = Math.Abs(x - me.Target.X), dy = Math.Abs(y - FootY(me.Target)), far = Placement.DistanceTo(me.Target, x, y - (FootY(me.Target) - me.Target.Y));
            return far >= _min && far <= _max && (!_inLine || Math.Min(dx, dy) <= 6);
        }

        // The nearest place at the right distance, from which the target is seen and where no other stands.
        private void Pick(Fighter me, Spot d)
        {
            (d.Has, d.Age) = (false, 40);
            int nearest = int.MaxValue, middle = (_min + _max) / 2;
            var others = me.Others;
            foreach (int far in new[] { middle, _min + 4, _max - 4 })
                for (int i = 0; i < 64; i += _inLine ? 16 : 4)
                {
                    var (x, y) = Around(me.Target, i, far);
                    int walk = me.Sprite.DistanceTo(x, y);
                    if (walk >= nearest || !me.Sprite.CanStandAt(x, y) || others.Any(o => o.Sprite.DistanceTo(x, y) < 20)
                        || !ZeldaGame.WalkMap.IsClear(new ZeldaGame.WalkMap.Walker { Floor = me.Sprite.Floor, OnePoint = true, Sees = true }, x, y, me.Target.X, FootY(me.Target)))
                        continue;
                    (d.X, d.Y, d.Has, nearest) = (x, y, true, walk);
                }
        }
    }

    private sealed class RetreatTactic : Tactic
    {
        private readonly int _speed, _until;
        public RetreatTactic(int speed, int until) => (_speed, _until) = (speed, until);

        public override void Update(Fighter me)
        {
            if (me.Distance >= _until)
            {
                me.Stand();
                return;
            }
            var d = me.Data<Spot>();
            if (--d.Age <= 0 || me.Sprite.DistanceTo(d.X, d.Y) <= 6)
            {
                d.Age = 30;
                int best = int.MinValue;
                for (int i = 0; i < 64; i += 4)
                    foreach (int far in new[] { 96, 48, 24 })
                    {
                        var (x, y) = Around(me.Sprite, i, far);
                        if (!me.Sprite.CanStandAt(x, y))
                            continue;
                        // far from the target, and not past it
                        int worth = Placement.DistanceTo(me.Target, x, y) * 2 - far / 2;
                        if (worth > best && ZeldaGame.WalkMap.IsClear(ZeldaGame.WalkMap.Of(me.Sprite.Slot), me.Sprite.X, me.Sprite.Y, x, y))
                            (d.X, d.Y, best) = (x, y, worth);
                        break;
                    }
                if (best == int.MinValue)
                    (d.X, d.Y) = (me.Sprite.X, me.Sprite.Y);
            }
            me.GoTo(d.X, d.Y, _speed);
        }
    }

    private sealed class HideTactic : Tactic
    {
        private readonly int _speed, _within;
        public HideTactic(int speed, int within) => (_speed, _within) = (speed, within);

        public override void Update(Fighter me)
        {
            var d = me.Data<Spot>();
            if (!me.CanSeeTarget && !d.Has)
            {
                me.Stand();
                return;
            }
            if (--d.Age <= 0)
            {
                (d.Has, d.Age) = (false, 60);
                int nearest = int.MaxValue;
                for (int far = 24; far <= _within; far += 24)
                    for (int i = 0; i < 64; i += 4)
                    {
                        var (x, y) = Around(me.Sprite, i, far);
                        if (far >= nearest || !me.Sprite.CanStandAt(x, y)
                            || ZeldaGame.WalkMap.IsClear(new ZeldaGame.WalkMap.Walker { Floor = me.Sprite.Floor, OnePoint = true, Sees = true }, x, y, me.Target.X, FootY(me.Target)))
                            continue;
                        if (me.Sprite.FindWay(x, y, _within * 2).Arrives)
                            (d.X, d.Y, d.Has, nearest) = (x, y, true, far);
                    }
            }
            if (d.Has && me.GoTo(d.X, d.Y, _speed) == WalkState.Arrived)
                d.Has = false;
            else if (!d.Has)
                me.Stand();
        }
    }
}
