using System.Collections.Generic;
using Triforge.ZeldaGame;

namespace Triforge.Api;

// Tiles of the overworld's map that keep the picture another area of the game gives them.
public sealed partial class TileRegistry
{
    // By world and side: the area (+ 1) of each 16-pixel tile that has one, by its column and row.
    private readonly Dictionary<(ModWorld World, bool Dark), Dictionary<(int X, int Y), byte>> s_looks = new();
    private TileRecolor s_lookPainter;

    /// <summary>
    /// The map's 16-pixel tiles of a rectangle shown as another area of the game shows them, whatever the look of the place they
    /// are in: its graphics, its colors, its water moving. They stay the game's tiles: what Link meets there does not change, and
    /// what is left of a bush once cut or of a rock once lifted is shown as in that area too.
    /// <code>
    /// // a pond of the Light World, six tiles by four, as the Dark World shows it (world pixels)
    /// Game.World.Tiles.SetLook(null, 0x700, 0xE00, 6 * 16, 4 * 16, AreaId.Pyramid);
    /// </code>
    /// </summary>
    /// <param name="world">A mod's world; null: the game's overworld.</param>
    /// <param name="x">World pixels, as Game.Link.X.</param>
    /// <param name="y">World pixels, as Game.Link.Y.</param>
    /// <param name="width">In pixels.</param>
    /// <param name="height">In pixels.</param>
    /// <param name="look">An area of the Light World or of the Dark World; null: the look of the place again.</param>
    /// <param name="darkWorld">The Dark World side of the game's overworld.</param>
    public void SetLook(ModWorld world, int x, int y, int width, int height, AreaId? look, bool darkWorld = false)
    {
        if (look is { } area && (uint)area >= 0x80)
            throw new System.ArgumentOutOfRangeException(nameof(look), $"{look}: only the areas of the Light World and of the Dark World have a look to give");
        var key = (world, world == null && darkWorld);
        if (!s_looks.TryGetValue(key, out var tiles))
        {
            if (look == null) return;
            s_looks[key] = tiles = new();
        }
        for (int ty = y >> 4; ty < y + height + 15 >> 4; ty++)
            for (int tx = x >> 4; tx < x + width + 15 >> 4; tx++)
                if (look is { } from) tiles[(tx, ty)] = (byte)((int)from + 1);
                else tiles.Remove((tx, ty));
        if (tiles.Count == 0)
            s_looks.Remove(key);
        if (s_looks.Count == 0)
        {
            s_lookPainter?.Remove();
            s_lookPainter = null;
        }
        else if (s_lookPainter == null)
        {
            s_lookPainter = RecolorTiles(PaintLook);
            s_lookPainter.IsMeantFor = (px, py) => LookHere(px, py) >= 0;
        }
    }

    /// <summary>The area the map's tile at a world pixel is shown as by <see cref="SetLook"/>; null: as its place shows it.</summary>
    public AreaId? LookAt(ModWorld world, int x, int y, bool darkWorld = false) =>
        s_looks.TryGetValue((world, world == null && darkWorld), out var tiles) && tiles.TryGetValue((x >> 4, y >> 4), out byte area) ? (AreaId)(area - 1) : null;

    // The same for the world Link is in now (-1: none).
    private int LookHere(int x, int y)
    {
        if (Ram.player_is_indoors != 0)
            return -1;
        var world = ModWorldRegistry.Instance.Current;
        return s_looks.TryGetValue((world, world == null && Ram.savegame_is_darkworld != 0), out var tiles) && tiles.TryGetValue((x >> 4, y >> 4), out byte area) ? area - 1 : -1;
    }

    // The game's own tile there now (as painted, or what is left of it), with the area's graphics and colors.
    private void PaintLook(ShownTile shown)
    {
        int look = shown.IsOverlay || shown.Read.Entry < 0 ? -1 : LookHere(shown.X, shown.Y);
        if (look < 0)
            return;
        int frame = (Ram.animated_tile_data_src - 0xa680) / 0x400;   // (the picture of the water the game copied last)
        var square = Game.Graphics.AreaSquare(look, shown.Read.Entry, frame is 1 or 2 ? frame : 0);
        ushort ground = Game.Graphics.AreaGround(look);
        // (where the map shows a picture behind its ground, the tile's own ground is drawn with it; over Link: what is behind)
        bool filled = shown.BehindColor == 0 && !shown.Read.High;
        bool changed = shown.BehindColor != 0 && shown.BehindColor != ground;
        for (int i = 0; i < square.Length; i++)
        {
            ushort color = square[i] != 0 || !filled ? square[i] : ground;
            changed |= shown.Read.Wanted[i] != color;
            shown.Read.Wanted[i] = color;
        }
        if (!changed)
            return;
        if (shown.BehindColor != 0)
            (shown.BehindColor, shown.BehindAt) = (ground, ulong.MaxValue);
        shown.Changed = true;
    }
}
