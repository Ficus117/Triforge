using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// The creatures that hate each other (<c>Game.Feuds</c>): two of them, whole kinds, or by any rule of the mod's (teams, a charm, a hurt).
/// Where two of them touch they hurt one another, and what one shoots hurts the other. That alone does not send them after each other: a <see cref="Squad"/> takes them for targets beside Link.
/// <code>
/// Game.Feuds.Between(new[] { EnemyId.BlueSwordSoldier, EnemyId.GreenSwordSoldier }, new[] { EnemyId.Octorok });   // kinds
/// Game.Feuds.Between(Game.Actors.Enemies.First(), Game.Actors.Enemies.Last());                                    // these two only
/// Game.Feuds.Rule = (who, whom) =&gt; who.Health &gt; whom.Health + 4 ? 2 : 0;                                      // anything
/// </code>
/// </summary>
public sealed class Feuds
{
    internal static Feuds Instance { get; } = new();

    private readonly Dictionary<(ActorType Who, ActorType Whom), int> _hates = new();
    private static readonly PropertyKey<Dictionary<Sprite, int>> kHated = new("Triforge.Feuds", null);
    private bool _installed, _single;
    private Func<Sprite, Sprite, int> _rule;

    private Feuds() { }

    /// <summary>There is a feud at all.</summary>
    public bool Any => _hates.Count > 0 || _single || _rule != null;

    /// <summary>Two kinds hate each other. <paramref name="damage"/>: the health a blow takes (the Fighter's Sword takes 2).</summary>
    public void Between(CreatureType a, CreatureType b, int damage = 2)
    {
        Hates(a, b, damage);
        Hates(b, a, damage);
    }

    /// <summary>Every kind of the one side hates every kind of the other.</summary>
    public void Between(IEnumerable<EnemyId> side, IEnumerable<EnemyId> other, int damage = 2)
    {
        ArgumentNullException.ThrowIfNull(other);
        var others = other.ToList();
        foreach (var a in side ?? throw new ArgumentNullException(nameof(side)))
            foreach (var b in others)
                Between(Game.Enemies[a], Game.Enemies[b], damage);
    }

    /// <summary>One kind hates another, which does not mind it: only the first hurts and goes for the second. 0: no longer.</summary>
    public void Hates(CreatureType who, CreatureType whom, int damage = 2)
    {
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(whom);
        if (damage <= 0)
        {
            _hates.Remove((who, whom));
            return;
        }
        _hates[(who, whom)] = damage;
        Install();
    }

    /// <summary>These two hate each other, whatever their kinds (of the same kind too), as long as both are there.</summary>
    public void Between(Sprite a, Sprite b, int damage = 2)
    {
        Hates(a, b, damage);
        Hates(b, a, damage);
    }

    /// <summary>This one hates that one, which does not mind it. 0: no longer, unless its kind does.</summary>
    public void Hates(Sprite who, Sprite whom, int damage = 2)
    {
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(whom);
        var hated = who.Properties.Get(kHated);
        if (damage <= 0)
        {
            hated?.Remove(whom);
            return;
        }
        if (hated == null)
            who.Properties.Set(kHated, hated = new Dictionary<Sprite, int>(ReferenceEqualityComparer.Instance));
        hated[whom] = damage;
        _single = true;
        Install();
    }

    /// <summary>
    /// A rule of the mod's own beside the feuds told one by one: what a blow of the first takes from the second, 0 for none. Asked often: something
    /// quick. Null: no rule. Another mod's may be there: ask it too for what this one does not decide.
    /// </summary>
    public Func<Sprite, Sprite, int> Rule
    {
        get => _rule;
        set
        {
            _rule = value;
            Install();
        }
    }

    private void Install()
    {
        if (_installed)
            return;
        _installed = true;
        EventHub.Instance.Frame.Ended.Subscribe(_ => Fight());
    }

    /// <summary>These two make peace (their kinds' feud, if any, goes on).</summary>
    public void End(Sprite a, Sprite b)
    {
        Hates(a, b, 0);
        Hates(b, a, 0);
    }

    /// <summary>Two kinds make peace.</summary>
    public void End(CreatureType a, CreatureType b)
    {
        _hates.Remove((a, b));
        _hates.Remove((b, a));
    }

    /// <summary>What a blow of the first takes from the second, 0 when it does not hate it.</summary>
    public int DamageOf(ActorType who, ActorType whom) => who != null && whom != null && _hates.TryGetValue((who, whom), out int damage) ? damage : 0;

    /// <summary>What a blow of this one takes from that one, 0 when it does not hate it: their own feud, else their kinds', else the <see cref="Rule"/>.</summary>
    public int DamageOf(Sprite who, Sprite whom)
    {
        if (who == null || whom == null || who == whom)
            return 0;
        if (_single && who.Properties.Get(kHated) is { } hated && hated.TryGetValue(whom, out int own))
            return own;
        return DamageOf(who.Type, whom.Type) is > 0 and var kinds ? kinds : Math.Max(0, _rule?.Invoke(who, whom) ?? 0);
    }

    /// <summary>The first hates the second.</summary>
    public bool AreFoes(Sprite who, Sprite whom) => DamageOf(who, whom) > 0;

    /// <summary>Those there now that a sprite hates (not what they shoot).</summary>
    public IEnumerable<Sprite> FoesOf(Sprite sprite) =>
        Any ? Game.Actors.Sprites.Where(s => s.Slot != sprite.Slot && s.IsAlive && AreFoes(sprite, s) && !s.IsShot && !s.IsScout) : Enumerable.Empty<Sprite>();

    // Each frame of play: those that touch, and the shots that hit.
    private void Fight()
    {
        if (!Any || !Game.World.IsPlaying || Game.Actors.AreHeld)
            return;
        var there = Game.Actors.Sprites.Where(s => s.IsAlive && !s.IsScout).ToList();
        foreach (var who in there)
        {
            bool shot = who.IsShot;
            var maker = shot ? who.Maker : who;   // (one that is gone: its kind's feuds go on)
            var kind = maker == null ? who.MakerType : null;
            if (maker == null && kind == null || !shot && !who.IsActive)
                continue;
            foreach (var whom in there)
            {
                if (whom == who || whom.Floor != who.Floor || !who.Touches(whom) || whom.IsShot)
                    continue;
                int damage = maker != null ? DamageOf(maker, whom) : DamageOf(kind, whom.Type);
                if (damage <= 0)
                    continue;
                if (whom.HurtBy(damage, who) && shot)
                {
                    Spend(who);
                    break;
                }
            }
        }
    }

    // A shot that hit is gone, as it goes when it hits Link.
    private static void Spend(Sprite shot)
    {
        switch (shot.GameType)
        {
            case SpriteId.OctorokRock: Triforge.ZeldaGame.Sprite.Sprite_Func3(shot.Slot); break;
            case SpriteId.Arrow: Triforge.ZeldaGame.Sprite.Sprite_ScheduleForBreakage(shot.Slot); break;
            case SpriteId.BombSoldier: break;   // (a bomb goes off by itself)
            default: shot.Remove(); break;
        }
    }
}
