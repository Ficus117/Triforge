using System;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;
using G = Triforge.ZeldaGame.Sprite;

namespace Triforge.Api;

public abstract partial class Sprite
{
    /// <summary>The sprite that shot, threw or made this one (an Octorok's rock, a soldier's arrow), while it is still there; null: none did, or it is gone.</summary>
    public Sprite Maker => MakerType is { } type && ActorTable.At(SpriteMakers.SlotOf(Slot)) is { } maker && (maker.Type == type || maker.ModType != null) ? maker : null;

    /// <summary>The game's type of the one that made it, even when that one is gone since; null: none did.</summary>
    public SpriteType MakerType => Exists && SpriteMakers.TypeOf(Slot) is >= 0 and var type && type < Game.Sprites.Count ? Game.Sprites[(SpriteId)type] : null;

    // What a guard sends ahead of him to look for Link (the game's Sprite_SpawnProbeAlways): invisible, and of the blue soldier's type. Not a creature: it
    // keeps to the game's own code, and nobody fights it.
    internal bool IsScout => ModType == null && Exists && sprite_type[Slot] == 0x41 && sprite_C[Slot] != 0;

    /// <summary>It was shot, thrown or dropped by another, whatever its type (a Stalfos's bone is of the Stalfos's own type).</summary>
    public bool IsShot => Exists && (Kind == ActorKind.Projectile || ModType == null && SpriteMakers.IsShot(Slot));

    /// <summary>
    /// Hit by something else than Link (another creature, a mod's trap): it loses health, flashes and is pushed back as by his sword, and
    /// dies as the game's enemies do. Nothing while it flashes, or when nothing can hurt it.
    /// </summary>
    /// <param name="amount">Health taken away (the Fighter's Sword takes 2, the Master Sword 4).</param>
    /// <param name="from">What hits it: it is pushed away from there; null: it is not pushed.</param>
    /// <param name="push">How hard, in 1/16 pixel a frame.</param>
    /// <returns>True when it was hurt.</returns>
    public bool HurtBy(int amount, IPlaced from = null, int push = 32)
    {
        int k = Slot;
        if (amount <= 0 || !IsAlive || sprite_state[k] == 10 || sprite_hit_timer[k] != 0 || (sprite_flags3[k] & 0x40) != 0)
            return false;
        // (what the game does of a blow of its own that takes so much: Sprite_GiveDamage)
        sprite_give_damage[k] = (byte)Math.Min(amount, 127);
        sprite_hit_timer[k] = 0x20;
        sprite_F[k] = 0;
        Misc.SpriteSfx_QueueSfx3WithPan(k, (byte)((sprite_flags[k] & 2) != 0 ? 0x21 : (sprite_flags5[k] & 0x10) != 0 ? 0x1c : 8));
        if (from != null)
        {
            var pushed = G.Sprite_ProjectSpeedTowardsLocation(k, (ushort)from.X, (ushort)from.Y, (byte)Math.Clamp(push, 0, 127));
            (sprite_x_recoil[k], sprite_y_recoil[k], sprite_F[k]) = ((byte)-(sbyte)pushed.x, (byte)-(sbyte)pushed.y, 15);
        }
        return true;
    }

    /// <summary>No wall stands between it and another thing (water and pits do not hide it), and both are on the same floor.</summary>
    public bool CanSee(IPlaced other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var (x, y) = PlaceOn(other);
        return Floor == other.Floor && WalkMap.IsClear(new WalkMap.Walker { Floor = Floor, OnePoint = true, Sees = true }, X, Y, x, y);
    }

    /// <summary>It could stand there: nothing that stops it is at that place (world pixels, as its own X and Y would be).</summary>
    public bool CanStandAt(int x, int y) => WalkMap.CanStand(WalkMap.Of(Slot), x, y);
}
