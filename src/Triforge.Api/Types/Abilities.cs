using System;

namespace Triforge.Api;

/// <summary>What a kind of creature can do besides walking and touching: what a strategy may go by (<see cref="Fighter.Can"/>).</summary>
[Flags]
public enum Abilities
{
    /// <summary>It walks and it touches.</summary>
    None = 0,
    /// <summary>It shoots or throws something from afar.</summary>
    Shoots = 1,
    /// <summary>It drops or throws bombs.</summary>
    Bombs = 2,
    /// <summary>It flies.</summary>
    Flies = 4,
    /// <summary>It lives in the water.</summary>
    Swims = 8,
    /// <summary>It works magic.</summary>
    Magic = 16,
}

public abstract partial class CreatureType
{
    private Abilities? _abilities;

    /// <summary>
    /// What it can do. The game's kinds say what their own code does; a mod may say otherwise, for a kind it gave a bow or took one from
    /// (null brings the kind's own back when set through <see cref="SetAbilities"/>).
    /// </summary>
    public Abilities Abilities
    {
        get => _abilities ?? OwnAbilities;
        set => _abilities = value;
    }

    /// <summary>Sets what it can do, null for its own.</summary>
    public void SetAbilities(Abilities? abilities) => _abilities = abilities;

    private protected virtual Abilities OwnAbilities => Abilities.None;

    // The game's kinds, as their own code acts.
    internal static Abilities OfGame(SpriteId id) => (int)id switch
    {
        0x08 or 0x0a or 0x12 or 0x46 or 0x47 or 0x48 or 0x49 or 0x80 or 0x86 or 0xa6 or 0xa7 or 0xd0 => Abilities.Shoots,
        0x55 => Abilities.Shoots | Abilities.Swims,
        0x9b => Abilities.Shoots | Abilities.Magic,
        0x11 or 0x20 or 0x4a => Abilities.Shoots | Abilities.Bombs,
        0xa8 or 0xa9 => Abilities.Shoots | Abilities.Bombs | Abilities.Flies,
        0x7a or 0xc1 or 0xd6 or 0xd7 => Abilities.Shoots | Abilities.Magic,
        0x00 or 0x01 or 0x02 or 0x0b or 0x0f or 0x10 or 0x19 or 0x23 or 0x24 or 0x6f or 0x79 => Abilities.Flies,
        0x81 or 0x94 or 0x9a => Abilities.Swims,
        _ => Abilities.None,
    };
}
