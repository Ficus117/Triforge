using Triforge.Api;

namespace Probe;

/// <summary>
/// PROBE=maptiles: the world map (X, Real world) shows the mods' tiles: a block of Lake Hylia's water put in front of
/// Link's house at load, a second one in play (300 frames after Link first walks outdoors: the map's picture made
/// again). PMAPOPEN=N opens the map N frames after (before 300: the first block only; after: both).
/// </summary>
internal static class ProbeMapTiles
{
    /// <summary>PMAP16=PAGE: the loaded area's map16 tiles, each kind once (sorted by id), drawn over the screen 16 a
    /// row, 14 rows a page (PAGE from 0), from 200 frames of play outdoors on; their ids logged "map16:" in that order.</summary>
    private static void Map16Atlas(ModContext ctx)
    {
        if (!int.TryParse(Game.Launch.Get("PMAP16"), out int page))
            return;
        int t = 0; List<int> ids = null; var pics = new Dictionary<int, ModImage>();
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying || Game.World.IsIndoors) return;
            if (++t < 200) return;
            if (ids == null)
            {
                var all = Game.World.Overworld.Snapshot();
                var set = new SortedSet<int>();
                foreach (int v in all) set.Add(v);
                ids = set.ToList();
                ctx.Log($"map16: area {Game.World.Area} {ids.Count} kinds: {string.Join(" ", ids)}");
                var sb = new System.Text.StringBuilder();
                for (int y = 0; y < all.GetLength(0); y++)
                {
                    for (int x = 0; x < all.GetLength(1); x++) sb.Append(all[y, x].ToString("x3")).Append(' ');
                    sb.AppendLine();
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(ctx.Folder, "map16.txt"), sb.ToString());
            }
            for (int i = 0; i < 224; i++)
            {
                int k = page * 224 + i;
                if (k >= ids.Count) break;
                if (!pics.TryGetValue(ids[k], out var im)) pics[ids[k]] = im = Game.World.Overworld.Map16Picture(ids[k]);
                Game.Graphics.DrawScreen(im, 0, (i % 16) * 16, (i / 16) * 16, 3);
            }
        });
    }

    /// <summary>PATTR=1: every 8 x 8 tile on the screen that is not open ground (Floor 0x00, tall grass 0x40) tinted
    /// red, its attribute's value logged once per kind ("attr:").</summary>
    private static void AttrOverlay(ModContext ctx)
    {
        if (Game.Launch.Get("PATTR") != "1")
            return;
        var red = new uint[64];
        for (int i = 0; i < 64; i++) red[i] = (i / 8 + i % 8) % 2 == 0 ? 0xff2020e0u : 0;
        var mark = new ModImage(8, 8, red);
        var seen = new HashSet<int>();
        int frames = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsOutdoorsOnScreen) return;
            var v = Game.World.View;
            if (++frames % 120 == 0)
            {
                int n = 0, x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
                for (int y = v.Y & ~7; y < v.Y + v.Height; y += 8)
                    for (int x = v.X & ~7; x < v.X + v.Width; x += 8)
                        if (Game.World.Tiles.BehaviorAt(x + 4, y + 4) == null)
                        { n++; x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                ctx.Log($"attr unknown: {n} in {x0}-{x1} x {y0}-{y1}, view {v.X},{v.Y} {v.Width}x{v.Height}");
            }
            for (int y = v.Y & ~7; y < v.Y + v.Height; y += 8)
                for (int x = v.X & ~7; x < v.X + v.Width; x += 8)
                {
                    int a = (int?)Game.World.Tiles.BehaviorAt(x + 4, y + 4) ?? -1;
                    if (seen.Add(a)) ctx.Log($"attr: {a:x2} at {x},{y}");
                    if (a is not (0x00 or 0x40)) Game.Graphics.DrawWorld(mark, 0, x, y, 3);
                }
        });
    }

    /// <summary>PTILEPICS=ID,ID,...: those map16 tiles as the area loaded shows them, saved in the Probe's folder
    /// (tile_ID.rgba: width, height, RGBA), 200 frames after Link first plays outdoors.</summary>
    private static void TilePics(ModContext ctx)
    {
        if (Game.Launch.Get("PTILEPICS") is not { Length: > 0 } list)
            return;
        int t = 0;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying || Game.World.IsIndoors || ++t != 200) return;
            foreach (var s in list.Split(','))
            {
                int id = Convert.ToInt32(s, 16);
                var im = Game.World.Overworld.Map16Picture(id);
                var px = im.GetPixels();
                var bytes = new byte[8 + px.Length * 4];
                BitConverter.GetBytes(im.Width).CopyTo(bytes, 0);
                BitConverter.GetBytes(im.Height).CopyTo(bytes, 4);
                Buffer.BlockCopy(px, 0, bytes, 8, px.Length * 4);
                System.IO.File.WriteAllBytes(ctx.PathOf($"tile_{s}.rgba"), bytes);
            }
            ctx.Log($"tilepics: {list}");
        });
    }

    /// <summary>PSPAWNSPRITE=ID:DX:DY[:KILL] (hex sprite id, pixels from Link): that game sprite put by Link 120 frames after he
    /// enters a room (a great fairy over her pond: its reflection on the water), killed KILL frames later (a boss's end).
    /// PANYWHERE=1: every sprite with its own graphics, as a mod asks it (LetSpritesWorkAnywhere).</summary>
    public static void SpawnBy(ModContext ctx)
    {
        TilePics(ctx);
        Map16Atlas(ctx);
        AttrOverlay(ctx);
        MapMarks(ctx);
        // PFINDSPRITE=ID: the rooms whose sprites have it, logged
        if (Game.Launch.Get("PFINDSPRITE") is { Length: > 0 } find)
        {
            byte want = (byte)Convert.ToInt32(find, 16);
            var rooms = new List<string>();
            for (int r = 0; r < 0x128; r++)
                if (Game.World.Rooms[(RoomId)r].Sprites.Any(sp => sp.Type == want && (sp.B1 & 0xe0) != 0xe0)) rooms.Add(r.ToString("x"));
            ctx.Log($"sprite {find} in rooms {string.Join(" ", rooms)}");
        }
        if (Game.Launch.Get("PSPAWNSPRITE") is not { Length: > 0 } arg)
            return;
        var a = arg.Split(':');
        int t = -1;
        Sprite put = null;
        if (Game.Launch.Get("PANYWHERE") == "1") Game.Rules.Enemies.LetSpritesWorkAnywhere();
        Game.Events.World.RoomEntered.Subscribe(_ => t = 0);
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (t >= 0 && a.Length > 3 && t == 120 + int.Parse(a[3]) && put != null)
            {
                put.Kill();
                ctx.Log($"killed {put.GameType} ({put.State})");
            }
            // PSPAWNLOG=1: what becomes of it, twice a second
            if (t > 120 && t % 30 == 0 && put != null && Game.Launch.Get("PSPAWNLOG") == "1")
                ctx.Log($"spawned one at {t - 120}: {put.State}, life {put.Health}, faces {put.Facing}, at {put.X:x4},{put.Y:x4}, Link {Game.Link.X:x4},{Game.Link.Y:x4}, room clear {Triforge.ZeldaGame.Sprite.Sprite_CheckIfScreenIsClear()}");
            if (t < 0 || ++t != 120)
                return;
            var id = (SpriteId)Convert.ToInt32(a[0], 16);
            Game.Sprites[id].Spawn(Game.Link.X + int.Parse(a[1]), Game.Link.Y + int.Parse(a[2]), s => put = s);
            ctx.Log($"spawned {id}");
        });
    }

    /// <summary>PMAPMARKS=1: purple squares made part of the map, a green point drawn at the window's size where the API says the
    /// middle of each shows, a frame round PROBE=maptiles' blocks of water, all logged every 30 pictures. PMAPAT=N opens the map at
    /// frame N of the program, wherever Link is outdoors.</summary>
    private static void MapMarks(ModContext ctx)
    {
        if (int.TryParse(Game.Launch.Get("PMAPAT"), out int openAt))
        {
            int frame = 0;
            Game.Events.Frame.Ended.Subscribe(_ =>
            {
                if (++frame < openAt || openAt < 0 || !Game.World.IsPlaying || Game.World.IsIndoors) return;
                openAt = -1;
                OpenMap(ctx);
            });
        }
        if (Game.Launch.Get("PMAPMARKS") != "1")
            return;
        var purple = new uint[4];
        Array.Fill(purple, 0xffff00ffu);
        var square = new ModImage(2, 2, purple);
        var places = new List<(int X, int Y)>();
        foreach (int y in new[] { 128, 1024, 2048, 3072, 3968 })
            foreach (int x in new[] { 128, 1024, 2048, 3072, 3968 })
            {
                places.Add((x, y));
                Game.World.Map.SetPicture(x - 16, y - 16, square);
                Game.World.Map.SetPicture(x - 16, y - 16, square, 0, true);
            }
        int pictures = 0;
        Game.Ui.Hud.AddFixed(p =>
        {
            var map = Game.World.Map;
            float shown = map.Presence;
            if (map.IsShown && pictures++ % 30 == 0)
                ctx.Log($"map marks: scroll {Game.Memory.BG2HOFS_copy2},{Game.Memory.BG2VOFS_copy2}, presence {shown:0.00}, zoom {map.Zoom:0.00}, middle of the world {map.PointOn(p, 2048, 2048)}, game's {(map.ScreenPoint(2048, 2048, out int sx, out int sy) ? p.GamePoint(sx, sy) : null)}, window {p.Width} x {p.Height}");
            if (shown <= 0 && Game.Launch.Get("PMAPMARKSALL") != "1")
                return;
            var green = new Microsoft.Xna.Framework.Color(0, 255, 0);
            foreach (var (x, y) in places)
                if (map.PointOn(p, x, y) is { } at)
                    p.Fill(new Microsoft.Xna.Framework.Rectangle((int)MathF.Floor(at.X) - 1, (int)MathF.Floor(at.Y) - 1, 3, 3), green);
            var yellow = new Microsoft.Xna.Framework.Color(255, 255, 0);
            foreach (int left in new[] { 2, 20 })
            {
                // (Link's house: area 2C, column 4, row 5 of the world's 8 x 8)
                int x0 = 4 * 512 + left * 16, y0 = 5 * 512 + 18 * 16, x1 = x0 + 8 * 16, y1 = y0 + 6 * 16;
                var c = new[] { map.PointOn(p, x0, y0), map.PointOn(p, x1, y0), map.PointOn(p, x1, y1), map.PointOn(p, x0, y1) };
                for (int i = 0; i < 4; i++)
                    if (c[i] is { } a && c[(i + 1) % 4] is { } b)
                        p.Line(a, b, 1, yellow);
            }
        });
    }

    public static void Start(ModContext ctx)
    {
        var lake = Game.World.Areas[AreaId.LakeHylia];
        int water = lake.OriginalTile(30, 40);
        var house = Game.World.Areas[AreaId.LinksHouse];
        bool tiles = Game.Launch.Get("PMAPBASE") != "1";   // PMAPBASE=1: no tile changed (the map as the game has it)
        if (tiles)
            for (int y = 18; y < 24; y++)
                for (int x = 2; x < 10; x++)
                    house.SetTile(x, y, water);
        ctx.Log($"maptiles: water tile {water} at LinksHouse (2-9, 18-23), large {house.IsLarge}, tiles {tiles}");
        int t = -1;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (t < 0 && Game.World.IsPlaying && !Game.World.IsIndoors) t = 0;
            if (t >= 0 && ++t == 300 && tiles)
            {
                for (int y = 18; y < 24; y++)
                    for (int x = 20; x < 28; x++)
                        house.SetTile(x, y, water);
                ctx.Log("maptiles: second block at LinksHouse (20-27, 18-23)");
            }
            // PMAPOPEN=N: the world map opened N frames after Link first walks outdoors (as the map button does)
            if (t >= 0 && int.TryParse(Game.Launch.Get("PMAPOPEN"), out int open) && t == open && Game.World.IsPlaying)
                OpenMap(ctx);
        });
    }

    // The world map opened, as the map button does.
    private static void OpenMap(ModContext ctx)
    {
        var m = Game.Memory;
        m.overworld_map_state = 0;
        m.saved_module_for_menu = m.main_module_index;
        m.submodule_index = 7;
        m.main_module_index = 14;
        ctx.Log($"map opened: Link at {Game.Link.X}, {Game.Link.Y}, view from {m.BG2HOFS_copy2}, {m.BG2VOFS_copy2}");
    }
}
