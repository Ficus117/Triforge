using Triforge.Api;

namespace Probe;

/// <summary>
/// PCOLORS=what[,what...]: the scenery in other colors (Game.World.Tiles.Recolor).
///   same    every tile drawn again in its own colors: the picture must not change by a pixel
///   autumn  all the greens to orange, at PCOLORSOFF=N off again at frame N in the world
///   bush    the bushes alone
///   ground  a rectangle around Link where he starts (outdoors or in a room), its edges inside tiles
///   at      the rectangle PCOLORSAT=x:y:width:height (world pixels), its reds to blue: one house's roof
///   card    the tile Link stands on as ShownAt gives it: enlarged, with its palette's colors, at the top of the screen
///   season  green, then slowly autumn from frame PCOLORSOFF on (Refresh)
///   violet  what the game lays over the land violet
///   table   in room 103 with Link at 8:8: the table alone
///   flowers every light petal in one of four colors, by its tile's place (RecolorTiles)
///   edges   each tile's own first row and column drawn, by RecolorTiles
///   over    what the game lays over the land (fog, rain, canopy) red
///   read    what ShownAt says of the tiles under Link and beside him, in the log
///   throw   one that throws: it goes off, the picture stays
///   vane    Kakariko's weathervane on the castle's lawn, as the guide shows it (Area.SetTile with a look)
/// </summary>
internal static class ProbeColors
{
    public static void Start(ModContext ctx)
    {
        if (Game.Launch.Get("PCOLORS") is not { } what)
            return;
        ctx.Log($"colors: {what}");
        foreach (string one in what.Split(','))
            Add(ctx, one);
    }

    private static uint Autumn(uint c) =>
        Recolor.Green(c) > Recolor.Red(c) && Recolor.Green(c) > Recolor.Blue(c) ? Recolor.Rgb(Recolor.Green(c) + 25, Recolor.Green(c) * 5 / 8, 40) : c;

    // (the plain grass, brighter than any leaf of a bush: it stays)
    private static uint Grass(uint c) => Recolor.Green(c) >= 140 ? c : 0;

    // (a red roof's own colors, not its wooden edge)
    private static bool IsBrick(uint c) => Recolor.Red(c) > Recolor.Green(c) + 30 && Math.Abs(Recolor.Green(c) - Recolor.Blue(c)) < 20;

    private static uint SwapRedBlue(uint c) => Recolor.Rgb(Recolor.Blue(c), Recolor.Green(c), Recolor.Red(c));

    private static uint Mix(uint a, uint b, int part) => Recolor.Rgb(
        Recolor.Red(a) + (Recolor.Red(b) - Recolor.Red(a)) * part / 32,
        Recolor.Green(a) + (Recolor.Green(b) - Recolor.Green(a)) * part / 32,
        Recolor.Blue(a) + (Recolor.Blue(b) - Recolor.Blue(a)) * part / 32);

    private static uint Red(uint c) => Recolor.Rgb(80 + (Recolor.Red(c) + Recolor.Green(c) + Recolor.Blue(c)) / 4, 0, 0);

    private static void Add(ModContext ctx, string what)
    {
        var tiles = Game.World.Tiles;
        int frames = 0;
        switch (what)
        {
            case "same": tiles.RecolorTiles(t => { t[0, 0] = t[0, 0]; t.Behind = t.Behind; }).Overlays = true; break;
            case "autumn":
                var autumn = tiles.Recolor(Autumn);
                if (Game.Launch.Get("PCOLORSOFF") is { } off)
                    Game.Events.Frame.Ended.Subscribe(_ => { if (Game.World.IsPlaying && ++frames == int.Parse(off)) autumn.On = false; });
                break;
            case "bush": tiles.Recolor(c => c == Grass(c) || Recolor.Green(c) <= Recolor.Red(c) ? c : Recolor.Rgb(Recolor.Green(c) + 60, Recolor.Red(c) / 2, 60), t => t.MapTile == OverworldTile.Bush); break;
            case "season":
                // green at first, to autumn from frame PCOLORSOFF on, in four seconds: Refresh asks for the colors again
                int start = int.Parse(Game.Launch.Get("PCOLORSOFF") ?? "120"), part = 0;
                var season = tiles.Recolor(c => Mix(c, Autumn(c), part));
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (!Game.World.IsPlaying || Math.Clamp((++frames - start) * 32 / 240, 0, 32) is var now && now == part)
                        return;
                    part = now;
                    season.Refresh();
                });
                break;
            case "violet": tiles.Recolor(c => Recolor.Rgb(Recolor.Green(c), Recolor.Red(c) / 2, Recolor.Green(c)), t => t.IsOverlay).Overlays = true; break;
            case "table":
                bool isPainted = false;
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (isPainted || Game.World.Room is not { } inside || ++frames < 60)
                        return;
                    isPainted = true;
                    tiles.RecolorInRoom(inside, (Game.Link.X & 511) - 32, (Game.Link.Y & 511) - 17, 48, 32, SwapRedBlue);
                });
                break;
            case "flowers":
                uint[] petals = { 0xff4040ff, 0xffff70c0, 0xff30d0ff, 0xffff9040 };
                tiles.RecolorTiles(t =>
                {
                    for (int y = 0; y < ShownTile.Size; y++)
                        for (int x = 0; x < ShownTile.Size; x++)
                            if (t[x, y] is not 0 and var c && Math.Min(Recolor.Red(c), Math.Min(Recolor.Green(c), Recolor.Blue(c))) > 150)
                                t[x, y] = petals[(t.X / 8 + t.Y / 8 * 3 & 0xff) % petals.Length];
                }, t => !t.IsOverlay && t.Room == null);
                break;
            case "ground":
                bool there = false;
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (there || !Game.World.IsPlaying || ++frames < 60)
                        return;
                    there = true;
                    if (Game.World.Room is { } room)
                        tiles.RecolorInRoom(room, (Game.Link.X & 511) - 37, (Game.Link.Y & 511) - 29, 83, 61, Red);
                    else
                        tiles.RecolorOutdoors(null, Game.Link.X - 37, Game.Link.Y - 29, 83, 61, Red, Game.World.IsDarkWorld);
                });
                break;
            case "at":
                if (Game.Launch.Get("PCOLORSAT")?.Split(':').Select(int.Parse).ToArray() is [var left, var top, var width, var height])
                    tiles.RecolorOutdoors(null, left, top, width, height, c => IsBrick(c) ? SwapRedBlue(c) : c);
                break;
            case "card":
            {
                const int scale = 6, side = ShownTile.Size * scale;
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (!Game.World.IsPlaying || tiles.ShownAt(Game.Link.X + 8, Game.Link.Y + 12) is not { } under)
                        return;
                    var pixels = new uint[side * (side + 8)];
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        int x = i % side, y = i / side;
                        pixels[i] = y < side ? under[x / scale, y / scale] is not 0 and var c ? c : 0xffff00ff : under.PaletteColor(1 + x / 3 % 15);
                    }
                    Game.Graphics.DrawScreen(new ModImage(side, side + 8, pixels), 0, 100, 40);
                });
                break;
            }
            case "edges":
                tiles.RecolorTiles(t =>
                {
                    for (int i = 0; i < ShownTile.Size; i++)
                        t[i, 0] = t[0, i] = t.IsLaid ? 0xff00ffff : t.Layer >= TileLayer.Upper ? 0xffff8000 : 0xff000000;
                });
                break;
            case "over": tiles.Recolor(Red, t => t.IsOverlay).Overlays = true; break;
            case "read":
                Game.Events.Frame.Ended.Subscribe(_ =>
                {
                    if (!Game.World.IsPlaying || ++frames != 60)
                        return;
                    for (int i = -2; i <= 2; i++)
                    {
                        var t = tiles.ShownAt(Game.Link.X + 8 + i * 16, Game.Link.Y + 12);
                        ctx.Log($"tile: {t}, map {t?.MapTile}, area {t?.Area}, room {t?.Room}, its color {t?[3, 3]:x8} number {t?.NumberAt(3, 3)} of the palette {(t == null ? 0 : t.PaletteColor(t.NumberAt(3, 3))):x8}");
                    }
                    ctx.Log($"far away: {tiles.ShownAt(-5000, -5000)?.ToString() ?? "nothing"}, over: {tiles.ShownAt(Game.Link.X, Game.Link.Y, TileLayer.Upper)?.ToString() ?? "nothing"}");
                });
                break;
            case "vane":
                var castle = Game.World.Areas[AreaId.HyruleCastle];
                var village = Game.World.Areas[AreaId.Kakariko];
                for (int y = 0; y < 4; y++)
                    for (int x = 0; x < 3; x++)
                        castle.SetTile(18 + x, 27 + y, village.OriginalTile(31 + x, 24 + y), AreaId.Kakariko);
                ctx.Log($"colors: the vane's look {tiles.LookAt(null, 1536 + 19 * 16, 1536 + 28 * 16)}, beside it {tiles.LookAt(null, 1536 + 23 * 16, 1536 + 28 * 16)?.ToString() ?? "its own"}");
                break;
            case "throw": tiles.Recolor(Red, t => t.X % 512 == 128 ? throw new InvalidOperationException("on purpose") : true); break;
            default: ctx.LogError($"colors: {what}?"); break;
        }
    }
}
