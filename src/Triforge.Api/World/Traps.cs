using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>What one of the game's traps does (<see cref="Trap"/>). Its enemies, balls and tiles are sprites like any other.</summary>
public enum TrapKind
{
    /// <summary>None: the place is free.</summary>
    None = 0,
    /// <summary>Does nothing by itself: the place one of the game's people walks to (the door the frightened villager runs to, the old man's cave).</summary>
    Marker = 1,
    /// <summary>Cannon balls from the four walls of the room, one at a time.</summary>
    RoomCannons = 2,
    /// <summary>Balls that roll down from its place, now and then a large one.</summary>
    RollingBalls = 3,
    /// <summary>Nothing: the game never finished it.</summary>
    Unused04 = 4,
    /// <summary>A Stalfos falls from the ceiling at its place, once a <see cref="PotTrap"/> of the room was set off or a chest that sets them off opened.</summary>
    FallingStalfos = 5,
    /// <summary>A snake falls from the ceiling at its place, once the wrong lever is pulled.</summary>
    SnakesOfWrongLever = 6,
    /// <summary>The room's floor slides under Link, until the first sprite of the room (its boss) dies.</summary>
    MovingFloor = 7,
    /// <summary>A Zol falls from the ceiling beside Link, again and again while there are fewer than five.</summary>
    FallingZols = 8,
    /// <summary>A Wallmaster falls on Link, again and again.</summary>
    Wallmasters = 9,
    /// <summary>The floor falls away tile after tile from its place, round a loop. A falling floor starts once its place is in sight (<see cref="Trap.HasStarted"/>).</summary>
    FallingFloorLoop = 10,
    /// <summary>The floor falls away up from its place, from side to side.</summary>
    FallingFloorZigzag = 11,
    /// <summary>The floor falls away to the right of its place.</summary>
    FallingFloorRight = 12,
    /// <summary>The floor falls away down from its place.</summary>
    FallingFloorDown = 13,
    /// <summary>The floor falls away to the left of its place.</summary>
    FallingFloorLeft = 14,
    /// <summary>The floor falls away up from its place.</summary>
    FallingFloorUp = 15,
    /// <summary>Pirogusu out of the hole of a left wall, while there are fewer than five.</summary>
    PirogusuOfLeftWall = 16,
    /// <summary>Pirogusu out of the hole of a right wall.</summary>
    PirogusuOfRightWall = 17,
    /// <summary>Pirogusu out of the hole of a top wall.</summary>
    PirogusuOfTopWall = 18,
    /// <summary>Pirogusu out of the hole of a bottom wall.</summary>
    PirogusuOfBottomWall = 19,
    /// <summary>The floor's tiles rise one after the other and fly at Link (<see cref="EnemyRules.FlyingTiles"/>: their places). The room is not cleared before the last one.</summary>
    FlyingTiles = 20,
    /// <summary>Four Wizzrobes around Link, again and again.</summary>
    Wizzrobes = 21,
    /// <summary>Zoros out of the hole that a bomb opened in the wall at its place.</summary>
    Zoros = 22,
    /// <summary>Sets off the room's <see cref="FallingStalfos"/> as Link comes near.</summary>
    PotTrap = 23,
    /// <summary>Four red Stalfos rise around Link as he comes near. The room is not cleared before.</summary>
    StalfosAmbush = 24,
    /// <summary>Leads the dance of the Armos Knights.</summary>
    ArmosKnights = 25,
    /// <summary>A bomb falls from the ceiling at its place, once the wrong lever is pulled.</summary>
    BombsOfWrongLever = 26,
}

/// <summary>
/// One of the game's eight places for traps (<see cref="TrapRegistry"/>): what is hidden in a room or an area and makes things
/// happen there, a floor that falls away, Wallmasters, cannon balls. One object per place: when its trap is over
/// (<see cref="Exists"/> false), another may take it.
/// </summary>
public sealed class Trap
{
    internal Trap(int place) => Place = place;

    /// <summary>Its place, 0 to 7.</summary>
    public int Place { get; }

    /// <summary>There is a trap in it now.</summary>
    public bool Exists => overlord_type[Place] != 0;

    /// <summary>What it does. Changed, it goes on as the other from where it is.</summary>
    public TrapKind Kind
    {
        get => (TrapKind)overlord_type[Place];
        set
        {
            overlord_type[Place] = (byte)TrapRegistry.Checked(value);
            DungBigRoom.OverlordsRan();
        }
    }

    /// <summary>Where it is, x (world pixels): what falls or comes out, it does there. A falling floor's moves along with it.</summary>
    public int X { get => Overlord.Overlord_GetX(Place); set => Overlord.Overlord_SetX(Place, (ushort)value); }
    /// <summary>Where it is, y (world pixels).</summary>
    public int Y { get => Overlord.Overlord_GetY(Place); set => Overlord.Overlord_SetY(Place, (ushort)value); }
    /// <summary>The floor it is on in a room with two levels: 0 the upper, 1 the lower (as Link's).</summary>
    public int Floor { get => overlord_floor[Place]; set => overlord_floor[Place] = (byte)value; }

    /// <summary>
    /// In rooms joined into one (<see cref="RoomRegistry.SetBigRoom"/>), the room it belongs to: it waits while Link is in another.
    /// Null: it goes on wherever he is. Always null out of joined rooms, where a trap is the room's.
    /// </summary>
    public RoomId? Room
    {
        get => DungBigRoom.OverlordRoom(Place) is >= 0 and int part ? (RoomId)RoomStore.PlayedAs(part) : null;
        set => DungBigRoom.SetOverlordRoom(Place, value is { } room ? RoomStore.Played((int)room) : -1);
    }

    /// <summary>How far it has gone: the floor's tiles fallen, the tiles sent flying, the frames since a lever was pulled.</summary>
    public int Step { get => overlord_gen1[Place]; set => overlord_gen1[Place] = (byte)Math.Clamp(value, 0, 255); }
    /// <summary>Its timer, counted by the game each frame or every other one: before the next tile, the next enemy.</summary>
    public int Timer { get => overlord_gen2[Place]; set => overlord_gen2[Place] = (byte)Math.Clamp(value, 0, 255); }
    /// <summary>A falling floor: it has been in sight, so it falls. Set it to have it fall without waiting for Link to see it.</summary>
    public bool HasStarted { get => overlord_gen3[Place] != 0; set => overlord_gen3[Place] = (byte)(value ? 1 : 0); }

    /// <summary>Takes it away; what it has put in the game stays.</summary>
    public void Remove()
    {
        overlord_type[Place] = 0;
        DungBigRoom.OverlordsRan();
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Kind} ({X}, {Y})";
}

/// <summary>
/// The traps of the room or the area Link is in (Game.World.Traps): those of the game, read, changed or taken away, and one's own.
/// The game has eight places for them. They go with the room: one of its own for every visit is in its list
/// (<see cref="RoomSprite.OfTrap"/>).
/// <code>
/// // no Wallmaster ever: each time Link enters a room
/// Game.Events.World.RoomEntered.Subscribe(e =>
/// {
///     foreach (var trap in Game.World.Traps.Where(t => t.Kind == TrapKind.Wallmasters))
///         trap.Remove();
/// });
/// </code>
/// </summary>
public sealed class TrapRegistry : IEnumerable<Trap>
{
    internal static readonly TrapRegistry Instance = new();

    private readonly Trap[] _places = Enumerable.Range(0, 8).Select(k => new Trap(k)).ToArray();

    private TrapRegistry() { }

    /// <summary>The game's eight places, with a trap or free.</summary>
    public IReadOnlyList<Trap> Places => _places;

    /// <summary>
    /// Puts a trap at a world position, on a floor (0 the upper, 1 the lower), as the game does as Link comes in. In rooms joined into one it
    /// belongs to the one it is put in (<see cref="Trap.Room"/>). Null when the eight places are taken.
    /// </summary>
    public Trap Spawn(TrapKind kind, int x, int y, int floor = 0)
    {
        if (Checked(kind) == TrapKind.None)
            throw new ArgumentOutOfRangeException(nameof(kind), "a trap is of a kind");
        var trap = Array.FindLast(_places, t => !t.Exists);
        if (trap == null)
            return null;
        int k = trap.Place;
        (trap.X, trap.Y, trap.Floor) = (x, y, floor);
        (trap.Step, trap.HasStarted) = (0, false);
        trap.Timer = kind switch { TrapKind.FallingFloorLoop or TrapKind.FallingFloorZigzag => 160, TrapKind.RollingBalls => 255, _ => 0 };
        overlord_spawned_in_area[k] = (byte)overworld_area_index;
        overlord_offset_sprite_pos[k] = 0xffff;   // (of no list of an area's)
        overlord_type[k] = (byte)kind;
        DungBigRoom.SetOverlordRoom(k, DungBigRoom.RoomAt(x, y));
        return trap;
    }

    /// <summary>Takes every trap away.</summary>
    public void Clear()
    {
        foreach (var trap in _places)
            trap.Remove();
        DungBigRoom.ForgetWaiting();
    }

    internal static TrapKind Checked(TrapKind kind) =>
        kind is >= TrapKind.None and <= TrapKind.BombsOfWrongLever ? kind : throw new ArgumentOutOfRangeException(nameof(kind));

    /// <summary>The traps there now.</summary>
    public IEnumerator<Trap> GetEnumerator() => _places.Where(t => t.Exists).ToList().GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
