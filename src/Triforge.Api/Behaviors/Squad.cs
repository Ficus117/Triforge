using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// Creatures that think together: a behavior put on any kinds or sprites (the game's enemies and bosses, the mods' own), each of which picks
/// one of its strategies (<see cref="Tactic"/>) by what it is, what it can do, how it fares and who is around.
/// <code>
/// var squad = new Squad(
///     Tactics.Retreat(20).When(me =&gt; me.HealthLeft &lt; 0.3),
///     Tactics.KeepBack(80, 128, 14).When(me =&gt; me.Can(Abilities.Shoots)),
///     Tactics.Rush(20).Most(1).For(60, 180).Rest(120),      // one at a time goes in
///     Tactics.Flank(18).Most(2).When(me =&gt; me.Others.Count &gt; 0),
///     Tactics.Surround(14, 56));                            // the others wait their turn around him
/// Game.Enemies[EnemyId.BlueSwordSoldier].Behavior = squad;
/// Game.Enemies[EnemyId.BlueArcher].Behavior = squad;
/// </code>
/// Each takes the first strategy in the list that suits it and has room left; <see cref="Choose"/> replaces that rule by the mod's own.
/// </summary>
public class Squad : Behavior
{
    private readonly List<Tactic> _tactics;
    private readonly List<Fighter> _members = new();

    /// <summary>A squad with its strategies, the ones it would rather take first.</summary>
    public Squad(params Tactic[] tactics)
    {
        ArgumentNullException.ThrowIfNull(tactics);
        if (tactics.Any(t => t == null))
            throw new ArgumentException("no strategy may be null", nameof(tactics));
        _tactics = tactics.ToList();
    }

    /// <summary>Its strategies in order. They may be added, taken away and moved while it runs.</summary>
    public IList<Tactic> Tactics => _tactics;

    /// <summary>How near another member is one of a fighter's <see cref="Fighter.Others"/>, and a foe a target, in pixels.</summary>
    public int Range { get; set; } = 256;

    /// <summary>How far apart the members keep as they walk, in pixels (0: they walk through one another).</summary>
    public int Space { get; set; } = 18;

    /// <summary>Each one thinks again every so many frames (not all on the same one).</summary>
    public int ThinkEvery { get; set; } = 12;

    /// <summary>The mod's own choice of a strategy, in place of the first that suits: any strategy, of the list or not; null: none, it does what <see cref="Idle"/> does.</summary>
    public Func<Fighter, Tactic> Choose { get; set; }

    /// <summary>The mod's own choice of a target; null (default): Link, or the nearest of those it hates (<see cref="Game.Feuds"/>).</summary>
    public Func<Fighter, IPlaced> ChooseTarget { get; set; }

    /// <summary>How much rather a member goes for one it hates than for Link: at 2 (default) one twice as far as he is counts as near; 1: the nearest, whoever it is.</summary>
    public double Hatred { get; set; } = 2;

    // ---- Seeing, and calling the others ----

    /// <summary>
    /// How far a member sees, in pixels, the way it faces and not through walls. 0 (default): they always know where their target is. With a
    /// sight, a member that has seen nothing and heard no call does what <see cref="Idle"/> does.
    /// </summary>
    public int Sight { get; set; }

    /// <summary>How far the call of one that sees its target carries, in pixels: the members within it know too. 0: they do not call.</summary>
    public int CallRange { get; set; } = 160;

    /// <summary>Who calls the others (null: every one that sees): <c>me => me.Type == lookout</c>.</summary>
    public Func<Fighter, bool> Callers { get; set; }

    /// <summary>For how many frames one stays on the alert once nobody sees the target any more.</summary>
    public int AlertFor { get; set; } = 300;

    /// <summary>What a member that knows of nothing does, or one no strategy suits (default: it wanders about).</summary>
    public IBehavior Idle { get; set; } = Behaviors.Wander(8, 40);

    /// <summary>A member saw its target, or was called: for a sound, a mark over its head. <see cref="Fighter.CalledBy"/> tells who called.</summary>
    public event Action<Fighter> Alerted;

    // ---- Its members ----

    /// <summary>The members acting now, by slot.</summary>
    public IReadOnlyList<Fighter> Members => _members;

    /// <summary>A sprite as a member of the squad that runs it; null when none does.</summary>
    public static Fighter MemberOf(Sprite sprite) => sprite?.Properties.Get(kFighter) is { IsCurrent: true } f ? f : null;

    private static readonly PropertyKey<Fighter> kFighter = new("Triforge.Squad", null);

    /// <summary>Every member within <paramref name="range"/> pixels of a place knows of its target from now on (an alarm bell, a shout).</summary>
    public void Alert(int x, int y, int range)
    {
        foreach (var f in _members.ToList())
            if (f.Sprite.DistanceTo(x, y) <= range)
                Wake(f, null);
    }

    internal void Wake(Fighter f, Fighter by)
    {
        bool knew = f.AlertLeft > 0;
        f.AlertLeft = AlertFor;
        if (knew)
            return;
        f.CalledBy = by;
        f.ThinkIn = 0;
        Alerted?.Invoke(f);
    }

    /// <summary>One frame of a member: what it sees, whom it goes for, its strategy.</summary>
    public override void Update(Actor actor)
    {
        if (actor is not Sprite sprite || sprite.IsShot)   // (some shots are of their shooter's kind)
        {
            actor.RunOriginal();
            return;
        }
        var me = MemberOf(sprite);
        if (me?.Squad != this)
        {
            me?.Leave();
            sprite.Properties.Set(kFighter, me = new Fighter(this, sprite));
        }
        me.Stamp = Clock;
        _members.RemoveAll(f => !f.IsCurrent);
        if (!_members.Contains(me))
        {
            _members.Add(me);
            _members.Sort((a, b) => a.Sprite.Slot - b.Sprite.Slot);
        }
        me.Begin();

        Look(me);
        if (Sight > 0 && me.AlertLeft == 0)
        {
            me.Take(null);
            Idling(me);
            return;
        }
        if (--me.ThinkIn < 0 || me.Tactic == null || !me.Tactic.Suits(me) || me.HasLeft || me.Tactic.Longest > 0 && me.Time >= me.Tactic.Longest)
            Think(me);
        if (me.Tactic is not { } tactic)
        {
            Idling(me);
            return;
        }
        me.Idling = false;
        if (tactic.GameLook)
        {
            sprite.RunOriginal(move: false);
            if (!sprite.Exists)
                return;
        }
        tactic.Update(me);
        me.Time++;
    }

    /// <summary>It is gone, or another behavior runs it.</summary>
    public override void Stop(Actor actor)
    {
        if (actor is Sprite sprite && MemberOf(sprite) is { } me && me.Squad == this)
        {
            me.Take(null);
            _members.Remove(me);
            sprite.Properties.Remove(kFighter);
        }
    }

    /// <summary>A member that is hurt knows where that came from.</summary>
    public override void Damaged(Actor actor, int amount)
    {
        if (actor is Sprite sprite && MemberOf(sprite) is { } me)
        {
            me.SinceHurt = 0;
            Wake(me, null);
        }
    }

    // The frames played, as the members' clock (another member seen this frame or the one before is there still).
    internal static int Clock => Ram.frame_counter;

    private void Idling(Fighter me)
    {
        if (!me.Idling)
        {
            me.Idling = true;
            Idle?.Start(me.Sprite);
        }
        if (Idle != null)
            Idle.Update(me.Sprite);
        else
            me.Sprite.RunOriginal();
    }

    private void Look(Fighter me)
    {
        if (Sight <= 0)
        {
            me.AlertLeft = AlertFor;
            return;
        }
        if (me.AlertLeft > 0)
            me.AlertLeft--;
        if ((me.Sprite.Slot + Clock) % 4 != 0)   // (a look every fourth frame is soon enough)
            return;
        me.Target = TargetOf(me);
        if (!me.Sees(me.Target))
            return;
        Wake(me, null);
        if (CallRange <= 0 || Callers != null && !Callers(me))
            return;
        foreach (var other in _members.ToList())
            if (other != me && other.Sprite.DistanceTo(me.Sprite) <= CallRange)
                Wake(other, me);
    }

    private IPlaced TargetOf(Fighter me)
    {
        if (ChooseTarget != null)
            return ChooseTarget(me) ?? Game.Link;
        IPlaced best = Game.Link;
        if (!Game.Feuds.Any)
            return best;
        // (the one it is after is worth a little more, not to turn from one to the other)
        int nearest = Distance(best);
        foreach (var foe in Game.Feuds.FoesOf(me.Sprite))
            if (Distance(foe) is var d && d < nearest && me.Sprite.DistanceTo(foe) <= Range && foe.Floor == me.Sprite.Floor)
                (best, nearest) = (foe, d);
        return best;

        int Distance(IPlaced one) => (int)(me.Sprite.DistanceTo(one) * (Equals(one, me.Target) ? 0.75 : 1) / (one is PlayerCharacter ? 1 : Math.Max(0.1, Hatred)));
    }

    private void Think(Fighter me)
    {
        me.ThinkIn = ThinkEvery + (me.Sprite.Slot & 3);
        me.Target = TargetOf(me);
        bool over = me.HasLeft || me.Tactic is { } t && t.Longest > 0 && me.Time >= t.Longest;
        if (me.Tactic != null && !over && me.Time < me.Tactic.Least && me.Tactic.Suits(me))
            return;
        if (over && me.Tactic != null)
            me.RestFrom(me.Tactic);
        var chosen = Choose != null ? Choose(me) : _tactics.FirstOrDefault(x => Has(me, x));
        me.Take(chosen, again: over);
    }

    /// <summary>A strategy suits a member now, there is room in it, and it has rested from it.</summary>
    public bool Has(Fighter me, Tactic tactic)
    {
        ArgumentNullException.ThrowIfNull(me);
        ArgumentNullException.ThrowIfNull(tactic);
        return !me.Rests(tactic) && tactic.Suits(me) && (tactic.AtMost <= 0 || _members.Count(f => f != me && f.Tactic == tactic) < tactic.AtMost);
    }
}

/// <summary>A member of a <see cref="Squad"/>: what a strategy knows of it, and how it moves it.</summary>
public sealed class Fighter
{
    private readonly Dictionary<Tactic, int> _rests = new();
    private readonly Dictionary<Type, object> _data = new();
    private readonly TargetTrack _track = new();
    private int _best, _clock;
    private IPlaced _target;

    internal int Stamp, ThinkIn;
    internal bool Idling, HasLeft;

    internal Fighter(Squad squad, Sprite sprite) => (Squad, Sprite, _target) = (squad, sprite, Game.Link);

    internal bool IsCurrent => Sprite.Exists && (byte)(Squad.Clock - Stamp) <= 1;

    /// <summary>Its squad.</summary>
    public Squad Squad { get; }
    /// <summary>The sprite itself, with all that can be done to it.</summary>
    public Sprite Sprite { get; }
    /// <summary>Its kind.</summary>
    public ActorType Type => Sprite.Type;
    /// <summary>It is of one of these kinds.</summary>
    public bool Is(params EnemyId[] kinds) => Sprite.ModType == null && Array.IndexOf(kinds, (EnemyId)(int)Sprite.GameType) >= 0;
    /// <summary>What its kind can do (<see cref="CreatureType.Abilities"/>).</summary>
    public Abilities Abilities => Sprite.CreatureType.Abilities;
    /// <summary>Its kind can do all of these.</summary>
    public bool Can(Abilities what) => (Abilities & what) == what;

    /// <summary>Whom it goes for: Link, or one it hates. A strategy may set another; it holds until it thinks again.</summary>
    public IPlaced Target
    {
        get => _target is Actor { IsAlive: false } and not PlayerCharacter ? Game.Link : _target;
        set => _target = value ?? Game.Link;
    }

    /// <summary>How far its target is, in pixels.</summary>
    public int Distance => Sprite.DistanceTo(Target);
    /// <summary>No wall is between it and its target.</summary>
    public bool CanSeeTarget => Sprite.CanSee(Target);
    /// <summary>What is left of its health, from 1 (the most it had) to 0.</summary>
    public double HealthLeft => _best == 0 ? 1 : Sprite.Health / (double)_best;
    /// <summary>Frames since it was last hurt (very many when it never was).</summary>
    public int SinceHurt { get; internal set; } = 1 << 20;

    /// <summary>The other members near it (<see cref="Squad.Range"/>), by slot.</summary>
    public IReadOnlyList<Fighter> Others => Squad.Members.Where(f => f != this && f.IsCurrent && f.Sprite.DistanceTo(Sprite) <= Squad.Range).ToList();

    /// <summary>Its strategy now; null: none.</summary>
    public Tactic Tactic { get; private set; }
    /// <summary>Frames it has been at it.</summary>
    public int Time { get; internal set; }

    /// <summary>It knows of its target: it saw it, was called or was hurt.</summary>
    public bool IsAlert => AlertLeft > 0;
    /// <summary>Frames left before it gives up on what it knew.</summary>
    public int AlertLeft { get; internal set; }
    /// <summary>The one whose call it heard; null: it saw for itself.</summary>
    public Fighter CalledBy { get; internal set; }

    /// <summary>It sees something: within the squad's <see cref="Squad.Sight"/>, no wall between, and before it (on the alert, or right beside it: any way).</summary>
    public bool Sees(IPlaced other)
    {
        int distance = Sprite.DistanceTo(other), sight = Squad.Sight;
        if (sight > 0 && distance > sight)
            return false;
        if (sight > 0 && !IsAlert && distance > 24)
        {
            int dx = other.X - Sprite.X, dy = other.Y - Sprite.Y;
            var (ahead, aside) = Sprite.Facing switch { Facing.Up => (-dy, dx), Facing.Down => (dy, dx), Facing.Left => (-dx, dy), _ => (dx, dy) };
            if (ahead < Math.Abs(aside))
                return false;
        }
        return Sprite.CanSee(other);
    }

    /// <summary>It calls the members within <paramref name="range"/> pixels: they know of the target too.</summary>
    public void Call(int range)
    {
        foreach (var other in Squad.Members.ToList())
            if (other != this && other.Sprite.DistanceTo(Sprite) <= range)
                Squad.Wake(other, this);
    }

    /// <summary>Its own number among the members at the same strategy against the same target (0 first, by slot), and how many they are.</summary>
    public (int Place, int Count) Among()
    {
        int place = 0, count = 0;
        foreach (var f in Squad.Members)
            if (f == this || f.IsCurrent && f.Tactic == Tactic && Equals(f.Target, Target))
            {
                if (f == this)
                    place = count;
                count++;
            }
        return (place, count);
    }

    /// <summary>A strategy's own data on it: made the first time, gone when it takes up another.</summary>
    public T Data<T>() where T : class, new()
    {
        if (!_data.TryGetValue(typeof(T), out object data))
            _data[typeof(T)] = data = new T();
        return (T)data;
    }

    /// <summary>It is done with its strategy: it thinks again at its next frame, and rests from this one (<see cref="Tactic.Rest"/>).</summary>
    public void Leave() => HasLeft = true;

    // ---- Moving and shooting ----

    /// <summary>
    /// Goes to a place by a way around the walls, for this frame. <paramref name="keepOut"/>: it goes around its target too, no nearer than
    /// that many pixels.
    /// </summary>
    public WalkState GoTo(int x, int y, int speed, int keepOut = 0)
    {
        Func<int, int, bool> avoid = null;
        if (keepOut > 0)
        {
            int tx = Target.X + 8, ty = Target.Y + (Target is PlayerCharacter ? 16 : 8);
            int near = Math.Min(keepOut, Math.Max(0, Distance - 8));   // (one already nearer may leave)
            avoid = (px, py) => (px - tx) * (px - tx) + (py - ty) * (py - ty) < near * near;
        }
        var state = Sprite.SteerTo(x, y, speed, avoid: avoid);
        KeepApart(speed);
        Sprite.FaceMovement();
        Sprite.Step();
        return state;
    }

    /// <summary>Goes to another thing.</summary>
    public WalkState GoTo(IPlaced other, int speed) => GoTo(other.X, other.Y + (other is PlayerCharacter ? 8 : 0), speed);

    // Its speed turned a little from the members nearer than the squad's space, so that they do not walk in one another.
    private void KeepApart(int speed)
    {
        int space = Squad.Space;
        if (space <= 0)
            return;
        int px = 0, py = 0;
        foreach (var other in Squad.Members)
        {
            if (other == this || !other.IsCurrent || other.Sprite.Floor != Sprite.Floor)
                continue;
            int dx = Sprite.X - other.Sprite.X, dy = Sprite.Y - other.Sprite.Y, away = Math.Abs(dx) + Math.Abs(dy);
            if (away >= space)
                continue;
            if (away == 0)   // (right on it: each its own way)
                (dx, dy, away) = (Sprite.Slot > other.Sprite.Slot ? 1 : -1, 0, 1);
            px += dx * speed * (space - away) / (space * away);
            py += dy * speed * (space - away) / (space * away);
        }
        if (px != 0 || py != 0)
            (Sprite.VelocityX, Sprite.VelocityY) = (Math.Clamp(Sprite.VelocityX + px, -speed, speed), Math.Clamp(Sprite.VelocityY + py, -speed, speed));
    }

    /// <summary>Stays where it is, facing its target.</summary>
    public void Stand()
    {
        Sprite.Stop();
        Face();
    }

    /// <summary>Faces its target.</summary>
    public void Face() => Sprite.Facing = Sprite.FacingToward(Target);

    /// <summary>How its target moves, in pixels a frame.</summary>
    public (double X, double Y) TargetSpeed => _track.Speed;

    /// <summary>Where to aim for a shot of that speed (1/16 pixel a frame) to meet its target; <paramref name="skill"/>: 1 right there, 0 where it is now.</summary>
    public (int X, int Y) Ahead(int shotSpeed, double skill = 1) => _track.Ahead(Sprite, Target, shotSpeed, skill);

    /// <summary>Shoots something at its target, ahead of it as well as it judges (<see cref="Ahead"/>). Null when there is no room for one more sprite.</summary>
    public Sprite Shoot(Shot projectile, int speed, double skill = 1, Action<Sprite> onReady = null)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        var (x, y) = Ahead(speed, skill);
        int floor = Sprite.Floor;
        Face();
        return projectile.Type.Spawn(Sprite.X, Sprite.Y, p =>
        {
            p.Floor = floor;
            SpriteMakers.Set(p.Slot, Sprite.Slot);
            projectile.MakeReady(p);
            p.SetVelocityToward(x, y, speed);
            p.FaceMovement();
            onReady?.Invoke(p);
        });
    }

    // ---- The squad's part ----

    internal void Begin()
    {
        _best = Math.Max(_best, Sprite.Health);
        _clock++;
        SinceHurt = Math.Min(SinceHurt + 1, 1 << 20);
        _track.Follow(Target);
    }

    internal bool Rests(Tactic tactic) => _rests.TryGetValue(tactic, out int until) && _clock < until;
    internal void RestFrom(Tactic tactic) => _rests[tactic] = _clock + tactic.Resting;

    internal void Take(Tactic tactic, bool again = false)
    {
        HasLeft = false;
        if (tactic == Tactic && !again)
            return;
        Tactic?.Stop(this);
        _data.Clear();
        Tactic = tactic;
        Time = 0;
        tactic?.Start(this);
    }
}
