using System;
using System.Collections.Generic;
using Triforge.ZeldaGame;

namespace Triforge.Api;

public sealed partial class WorldRegistry
{
    /// <summary>
    /// The way an ordinary walker of 16 x 16 pixels could take from one place to another of the area or the room Link is in, around walls,
    /// pits and water (a sprite's own: <see cref="Sprite.FindWay"/>).
    /// </summary>
    /// <param name="fromX">Where it starts, world pixels (the top left of its body).</param>
    /// <param name="fromY">Where it starts.</param>
    /// <param name="toX">Where it goes.</param>
    /// <param name="toY">Where it goes.</param>
    /// <param name="floor">In a room, 0 the upper floor, 1 the lower (left out: Link's).</param>
    /// <param name="reach">How far from its start it looks, in pixels each side (64 to 1024).</param>
    /// <param name="avoid">Places to keep out of: told a world pixel, the middle of its body, true keeps it out.</param>
    public Way FindWay(int fromX, int fromY, int toX, int toY, int? floor = null, int reach = 512, Func<int, int, bool> avoid = null)
    {
        var walker = new WalkMap.Walker { Floor = floor ?? Ram.link_is_on_lower_level, Avoids = avoid };
        var found = new List<int>();
        bool arrives = WalkMap.Find(walker, fromX, fromY, toX, toY, reach, found);
        return Way.From(fromX, fromY, found, arrives);
    }
}
