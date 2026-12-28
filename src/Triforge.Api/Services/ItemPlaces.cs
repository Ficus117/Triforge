using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>Whether Link can get to a place with what he has (<see cref="ItemPlace.Reach"/>).</summary>
public enum PlaceReach
{
    /// <summary>Not known: it is being worked out, or the mod that tells the places does not say it.</summary>
    Unknown,
    /// <summary>He cannot.</summary>
    No,
    /// <summary>Perhaps: it depends on something the player has not seen yet.</summary>
    Maybe,
    /// <summary>He can.</summary>
    Yes,
}

/// <summary>
/// A place where there is something to find, in a game whose items were moved about (a randomizer's): a chest, a gift, a
/// thing lying there. Only what the player may know of it (<see cref="ItemPlaces"/>).
/// </summary>
public sealed class ItemPlace
{
    /// <summary>Its name, as the seed calls it ("Sahasrahla's Hut - Left").</summary>
    public string Name { get; init; } = "";
    /// <summary>The place of the world's map it is shown at ("Sahasrahla's Hut", "Eastern Palace"): all of a dungeon's are at its door.</summary>
    public string Spot { get; init; } = "";
    /// <summary>That place of the map is in the Dark World.</summary>
    public bool IsDarkWorld { get; init; }
    /// <summary>Where it is on the map, in pixels of its world (0-4095 from the left).</summary>
    public int X { get; init; }
    /// <summary>Where it is on the map, in pixels of its world (0-4095 from the top).</summary>
    public int Y { get; init; }
    /// <summary>What was there was taken.</summary>
    public bool IsTaken { get; init; }
    /// <summary>Whether Link can get there with what he has.</summary>
    public PlaceReach Reach { get; init; }
    /// <summary>The item the player saw there without taking it, by its name in the seed; null: not seen (it is never said before).</summary>
    public string SeenItem { get; init; }

    /// <summary>Its name and what is known of it, for logs.</summary>
    public override string ToString() => $"{Name} ({(IsTaken ? "taken" : Reach.ToString())})";
}

/// <summary>
/// The places where there is something to find (<see cref="ItemRegistry.Places"/>), as the mod that moves the items about
/// tells them to the others: the Randomizer does it for the seed being played. For a mod that shows them its own way (a map, a
/// list, a second screen). It tells what the player may know and nothing else: a place behind a door nobody went through
/// yet, in a seed whose doors are mixed, is not in the list.
/// </summary>
public sealed class ItemPlaces
{
    /// <summary>The one ItemPlaces (<c>Game.Items.Places</c> gives it).</summary>
    internal static readonly ItemPlaces Instance = new();

    private readonly List<(ModContext Context, Func<IReadOnlyList<ItemPlace>> Places)> _tellers = new();

    private ItemPlaces() { }

    /// <summary>A mod tells the places of the game being played now (false: the original game, or a seed played without its tracker).</summary>
    public bool AreKnown => Now().Places != null;

    /// <summary>The mod that tells them now (its <see cref="Mod.Id"/>), null when none does.</summary>
    public string ToldBy => Now().Mod;

    /// <summary>
    /// The places, empty when no mod tells them. The same list is given until something in it changes, then another one: a
    /// mod that works something out of it does it again only then. It may be read at every frame.
    /// </summary>
    public IReadOnlyList<ItemPlace> All => Now().Places ?? Array.Empty<ItemPlace>();

    /// <summary>A place by its name (any case), null when it is not in the list.</summary>
    public ItemPlace Find(string name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// For the mod that moves the items about: gives what tells the places, called each time they are read. It returns null
    /// while there is nothing to tell (another game file, no seed), and the same list as long as nothing in it changed.
    /// </summary>
    /// <param name="context">The mod's own context.</param>
    /// <param name="places">What gives the places as they are now.</param>
    public void Tell(ModContext context, Func<IReadOnlyList<ItemPlace>> places) =>
        _tellers.Add((context ?? throw new ArgumentNullException(nameof(context)), places ?? throw new ArgumentNullException(nameof(places))));

    private (string Mod, IReadOnlyList<ItemPlace> Places) Now()
    {
        for (int i = 0; i < _tellers.Count; i++)
        {
            var (context, places) = _tellers[i];
            try
            {
                if (places() is { } list) return (context.Mod.Id, list);
            }
            catch (Exception e)
            {
                context.Log($"the places told to the other mods: {e}");
                _tellers.RemoveAt(i--);   // (it would fail at every frame)
            }
        }
        return default;
    }
}
