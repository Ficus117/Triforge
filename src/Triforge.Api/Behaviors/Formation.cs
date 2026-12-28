using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// The shape a group keeps as it goes (<see cref="Tactics.March(Formation, int, Func{Fighter, IPlaced}, int, Func{Fighter, bool})"/>): each one's place
/// from the leader, the way he goes. The ready ones, or a mod's own:
/// <code>
/// var arrowhead = new Formation((place, count) =&gt; (-12 * place, place % 2 == 0 ? 10 * place : -10 * place));
/// </code>
/// </summary>
public sealed class Formation
{
    private readonly Func<int, int, (int Ahead, int Aside)> _place;

    /// <summary>A shape of the mod's own: told a member's place (1 and up; 0 is the leader) and how many they are, how many pixels ahead of the leader (below 0: behind) and to his right it goes.</summary>
    public Formation(Func<int, int, (int Ahead, int Aside)> place) => _place = place ?? throw new ArgumentNullException(nameof(place));

    /// <summary>A member's place from the leader's.</summary>
    public (int Ahead, int Aside) PlaceOf(int place, int count) => place == 0 ? (0, 0) : _place(place, count);

    /// <summary>One behind the other.</summary>
    public static Formation Column(int space = 20) => new((i, n) => (-space * i, 0));

    /// <summary>Side by side, the leader in the middle.</summary>
    public static Formation Line(int space = 22) => new((i, n) => (0, Side(i) * space));

    /// <summary>A wedge, the leader at its point.</summary>
    public static Formation Wedge(int space = 20) => new((i, n) => (-space * ((i + 1) / 2), Side(i) * space));

    /// <summary>Rows of <paramref name="wide"/>, the leader in the middle of the first.</summary>
    public static Formation Block(int wide = 3, int space = 22) =>
        new((i, n) => (-space * (i / Math.Max(1, wide)), Side(i % Math.Max(1, wide)) * space));

    /// <summary>Around the leader: he is the one they keep safe.</summary>
    public static Formation Circle(int distance = 32) =>
        new((i, n) => Turned(distance, 0, 64 * (i - 1) / Math.Max(1, n - 1)));

    // 1, -1, 2, -2...: the right, the left, farther right...
    private static int Side(int i) => i % 2 == 0 ? -(i / 2) : (i + 1) / 2;

    // Ahead and aside turned by a way of the 64 (0 right, on toward down)
    internal static (int X, int Y) Turned(int ahead, int aside, int way)
    {
        var (c, s) = Tactics.Way(way);
        return ((ahead * c - aside * s) / 1024, (ahead * s + aside * c) / 1024);
    }
}

public static partial class Tactics
{
    /// <summary>
    /// The members at it go together, in formation: the first of them leads and finds the way for all, the others keep their places from him. Where
    /// there is no room for the shape (a gate, a bridge, a corner) they follow in his steps one by one, and form up again past it; he waits for
    /// those left behind. When he falls, the next one leads.
    /// </summary>
    /// <param name="formation">The shape they keep.</param>
    /// <param name="speed">How fast they go, 1/16 pixel per frame; those out of place hurry.</param>
    /// <param name="to">Where the leader takes them (null: his target).</param>
    /// <param name="stopAt">He stops them that far from it, in pixels.</param>
    /// <param name="leader">Who leads rather than another (null: the first by slot).</param>
    public static Tactic March(Formation formation, int speed, Func<Fighter, IPlaced> to = null, int stopAt = 0, Func<Fighter, bool> leader = null) =>
        new MarchTactic(formation, speed, me => (to?.Invoke(me) ?? me.Target) is var there ? (there.X, FootY(there)) : default, stopAt, leader);

    /// <summary>The same through places one after the other, in world pixels, then to the first again: a patrol.</summary>
    public static Tactic March(Formation formation, int speed, params (int X, int Y)[] places)
    {
        if (places == null || places.Length == 0)
            throw new ArgumentException("a march needs a place at least", nameof(places));
        return new MarchTactic(formation, speed, places.ToArray());
    }

    private sealed class MarchTactic : Tactic
    {
        private const int kSteps = 128, kBetween = 4;   // the leader's steps: his places every 4 pixels
        private readonly Formation _formation;
        private readonly int _speed, _stopAt;
        private readonly Func<Fighter, (int X, int Y)> _to;
        private readonly Func<Fighter, bool> _leader;
        private readonly (int X, int Y)[] _places;

        public MarchTactic(Formation formation, int speed, Func<Fighter, (int, int)> to, int stopAt, Func<Fighter, bool> leader) =>
            (_formation, _speed, _to, _stopAt, _leader) = (formation ?? throw new ArgumentNullException(nameof(formation)), speed, to, stopAt, leader);

        public MarchTactic(Formation formation, int speed, (int, int)[] places) : this(formation, speed, null, 0, null) => _places = places;

        // The leader's: where he has been, the way the shape looks, the place of a patrol he goes to
        private sealed class Lead
        {
            public readonly List<(int X, int Y)> Steps = new();
            public int Way = -1, Next, Stuck;
            public bool Halted;
        }

        public override void Update(Fighter me)
        {
            var group = me.Squad.Members.Where(f => f.IsCurrent && f.Tactic == this).ToList();
            var first = (_leader == null ? null : group.FirstOrDefault(_leader)) ?? group[0];
            var lead = first.Data<Lead>();
            if (me == first)
                Go(me, lead, group);
            else
                Follow(me, first, lead, group);
        }

        private void Go(Fighter me, Lead lead, List<Fighter> group)
        {
            var s = me.Sprite;
            if (lead.Steps.Count == 0 || Placement.DistanceTo(s, lead.Steps[^1].X, lead.Steps[^1].Y) >= kBetween)
            {
                lead.Steps.Add((s.X, s.Y));
                if (lead.Steps.Count > kSteps)
                    lead.Steps.RemoveAt(0);
            }
            var (x, y) = _places != null ? _places[lead.Next % _places.Length] : _to(me);
            if (_places != null && s.DistanceTo(x, y) <= 6)
                (x, y) = _places[lead.Next = (lead.Next + 1) % _places.Length];
            if (lead.Way < 0)
                lead.Way = WayOf(x - s.X, y - s.Y);

            int left = s.DistanceTo(x, y);
            lead.Halted = _places == null && left <= Math.Max(_stopAt, 2) + (lead.Halted ? 12 : 0);
            // (he slows for those out of place, but does not wait for one that cannot come)
            int late = group.Where(f => f != me).Select(f => f.Sprite.DistanceTo(s)).DefaultIfEmpty(0).Max();
            int row = Enumerable.Range(0, group.Count).Select(i => _formation.PlaceOf(i, group.Count)).Max(p => Math.Abs(p.Ahead) + Math.Abs(p.Aside));
            int pace = late > row + 48 && late < row + 200 ? _speed / 3 : late > row + 20 && late < row + 200 ? _speed * 2 / 3 : _speed;
            if (lead.Halted)
            {
                me.Stand();
                Turn(lead, WayOf(x - s.X, y - s.Y));
                return;
            }
            var state = s.WalkTo(x, y, Math.Max(4, pace));
            // (a place of the patrol he cannot get to: after a second as near as he can, the next one)
            lead.Stuck = state == WalkState.NoWay && s.VelocityX == 0 && s.VelocityY == 0 ? lead.Stuck + 1 : 0;
            if (_places != null && lead.Stuck > 60)
                (lead.Next, lead.Stuck) = ((lead.Next + 1) % _places.Length, 0);
            if (s.VelocityX != 0 || s.VelocityY != 0)
                Turn(lead, WayOf(s.VelocityX, s.VelocityY));
        }

        // The shape turns with him, not at once: those at its ends could not follow
        private static void Turn(Lead lead, int way)
        {
            int by = (way - lead.Way + 32 & 63) - 32;
            lead.Way = lead.Way + Math.Clamp(by, -1, 1) & 63;
        }

        private void Follow(Fighter me, Fighter first, Lead lead, List<Fighter> group)
        {
            int place = 0;
            foreach (var f in group)
            {
                if (f != first)
                    place++;
                if (f == me)
                    break;
            }
            var s = me.Sprite;
            var (ahead, aside) = _formation.PlaceOf(place, group.Count);
            var (ox, oy) = Formation.Turned(ahead, aside, Math.Max(0, lead.Way));
            int x = first.Sprite.X + ox, y = first.Sprite.Y + oy;
            // no room there, or something between him and that place: in his steps, each behind the one before
            if (!s.CanStandAt(x, y) || !WalkMap.IsClear(WalkMap.Of(s.Slot), first.Sprite.X, first.Sprite.Y, x, y))
            {
                int back = lead.Steps.Count - 1 - place * 20 / kBetween;
                if (lead.Steps.Count > 0)
                    (x, y) = lead.Steps[Math.Max(0, back)];
            }
            int off = s.DistanceTo(x, y);
            if (off <= 2 && lead.Halted)
            {
                me.Stand();
                return;
            }
            // (in place it goes as he goes; out of place it hurries, the more the farther)
            s.WalkTo(x, y, Math.Clamp(_speed + (off - 6) * 2, Math.Max(4, _speed / 2), _speed * 7 / 4));
            if (lead.Halted && off <= 4)
                me.Face();
        }
    }
}
