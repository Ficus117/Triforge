using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.ZeldaGame;
using Sprite = Triforge.Api.Sprite;

namespace Probe;

/// <summary>
/// What a mod that makes its own places needs from the engine (API 14.6).
/// <list type="bullet">
/// <item>PROBE=bigroom PBIGT=traps (PENEMIES=1 PSCRIPT="20-135:32"): a 2 x 1 (0x1300 W, 0x1301 E) with six ambushes (four red Stalfos around
/// Link) in each room, twelve traps for the game's eight places, and a shutter opened by the clearing of each room. Link goes into E, sets
/// off three of its ambushes, comes back to W for its six, then ends E's: each must give its four Stalfos (more than the game's sixteen
/// slots together), and the shutters, those of one room played as one, open together with the last of both. Then Game.World.Traps: one put beside Link that belongs to W, given
/// to E, eight more, all taken away. PSAVE=N PLOAD=M: a state in the middle. 'traps' lines</item>
/// <item>PROBE=bigroom PBIGT=slots (the same): one room (0x1310), a Debirando and its pit, rats up to the game's sixteen. What the game itself makes
/// has no place, then has one once a rat left its slot (Sprite.LeaveGameSlot): the rat goes on, the same object; so do the Debirando
/// and its pit, which still know each other; asked from a sprite's turn, refused. 'slots' lines</item>
/// <item>PROBE=bigroom PBIGT=stands (the same): a mod's room (0x1320) that is one of the game's (Room.StandsFor: the first with a chest and a key
/// door among its first four): its chest opened and its door unlocked in the mod's room, then the game's room itself entered: both must be
/// open; the chest closed again there, and the mod's room entered again. 'stands' lines: the room each says, the flags, the item's source</item>
/// <item>PROBE=bigroom PBIGT=behind (the same, with TF_SMOOTHSHOT and motion smoothing): one room (0x1330) with columns of floor taken away, a red stripe
/// behind each placed in the world (DrawBackdropWorld), a blue one placed on the screen by the mod (DrawBackdrop), Link walking across: between two
/// frames the red one stays at the same distance from the floor's edge, the blue one does not</item>
/// </list>
/// </summary>
internal static class ProbeWays
{
    public delegate void Walk(int room, int x, int y, string what, int timeout);

    public static int Start(string test, ModContext ctx, Func<RoomDefinition> newRoom, Walk go, Action<Buttons, int, string> hold, Action<string, Action> act,
                            Func<string> where)
    {
        // Link is never hurt: what he meets is counted, not fought
        Game.Events.Frame.Ended.Subscribe(_ => Ram.countdown_for_blink = 16);
        return test switch
        {
            "traps" => Traps(ctx, newRoom, go, hold, act, where),
            "slots" => Slots(ctx, newRoom, go, hold, act, where),
            "behind" => Behind(newRoom, go),
            _ => Stands(ctx, newRoom, go, hold, act, where),
        };
    }

    private static List<int[]> Waiting => (List<int[]>)typeof(DungBigRoom).GetField("s_waiting", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
    private static List<Sprite> All(SpriteId id) => Game.Actors.Sprites.Where(s => s.GameType == id).ToList();
    private static void WayIn(RoomDefinition d)
    {
        d.Doors[2].Add(new RoomDoor(Facing.Down, 7, 0));
        d.Doors[2].Add(new RoomDoor(Facing.Down, 7, RoomDoorType.ExitToOverworld));
    }

    private static int Traps(ModContext ctx, Func<RoomDefinition> newRoom, Walk go, Action<Buttons, int, string> hold, Action<string, Action> act, Func<string> where)
    {
        const int W = 0x1300, E = 0x1301;
        (int x, int y)[] at = { (5, 8), (13, 8), (23, 8), (5, 20), (13, 20), (23, 20) };
        var w = newRoom();
        var e = newRoom();
        WayIn(w);
        foreach (var d in new[] { w, e })
        {
            foreach (var (x, y) in at)
                d.Sprites.Add(RoomSprite.OfTrap(TrapKind.StalfosAmbush, x, y));
            d.Tag1 = RoomTag.ClearRoomToOpen;
            d.Doors[2].Add(new RoomDoor(d == w ? Facing.Left : Facing.Right, d == w ? 1 : 7, RoomDoorType.Shutter));   // (on the outer side)
        }
        ctx.Log($"traps list: {string.Join(" ", w.Sprites.Select(s => $"{s.IsTrap}:{s.Trap}@{s.X},{s.Y}").Distinct())}");
        Game.World.Rooms[(RoomId)W].Set(w);
        Game.World.Rooms[(RoomId)E].Set(e);
        Game.World.Rooms.SetBigRoom((RoomId)W, 2, 1, true);
        int Word(int room, int adr) => DungBigRoom.PartRam(room, adr) | DungBigRoom.PartRam(room, adr + 1) << 8;
        void Log(string what)
        {
            var s = All((SpriteId)0xa7);
            ctx.Log($"traps {what}: {where()} places {string.Join(" ", Game.World.Traps.Select(t => $"{t.Place}:{t.Kind}/{(int)(t.Room ?? 0):x}"))} waiting {string.Join(" ", Waiting.Select(o => $"{o[1]:x}/{o[0]:x}"))} | " +
                    $"stalfos {s.Count} in the game's slots {s.Count(x => x.IsInGameSlot)} beyond {s.Count(x => !x.IsInGameSlot)} | shutters down W {Word(W, 0x468)} E {Word(E, 0x468)}");
        }
        void Over(int room, int i, string name)
        {
            go(room, at[i].x * 16 + 8, 0x100, "above or below it", 300);
            go(room, at[i].x * 16 + 8, at[i].y * 16 + 12, $"{name}'s ambush {i}", 200);
            hold(Buttons.None, 10, "...");
            act("count", () => Log($"{name}'s ambush {i}"));
            go(room, at[i].x * 16 + 8, 0x100, "back", 200);
        }
        void KillAll(string name)
        {
            act("kill", () => { foreach (var s in All((SpriteId)0xa7)) s.Kill(); });
            hold(Buttons.None, 160, "they die");
            act("dead", () => { foreach (var s in Game.Actors.Sprites.OfType<Pickup>().ToList()) s.Remove(); Log(name); });
        }
        go(W, 0x100, 0x1a0, "up", 300);
        go(W, 0x100, 0x100, "up", 300);
        act("in", () => Log("in W"));
        go(E, 0x20, 0x100, "into E", 500);
        hold(Buttons.None, 5, "...");
        act("E", () => Log("in E: its six are there"));
        for (int i = 0; i < 3; i++) Over(E, i, "E");
        KillAll("E's three gone (both shutters down)");
        go(E, 0x20, 0x100, "back", 400);
        go(W, 0x1d0, 0x100, "into W", 400);
        hold(Buttons.None, 5, "...");
        act("W", () => Log("in W: its six are there"));
        for (int i = 0; i < 6; i++) Over(W, i, "W");
        act("four in E", () => Log("W's six gone, their Stalfos alive (both down)"));
        KillAll("W's Stalfos dead, three ambushes left in E (both down)");
        go(W, 0x1d0, 0x100, "to E", 400);
        go(E, 0x20, 0x100, "into E", 400);
        for (int i = 3; i < 6; i++) Over(E, i, "E");
        KillAll("the last ones gone (both up)");
        Trap mine = null;
        act("of one's own", () =>
        {
            mine = Game.World.Traps.Spawn(TrapKind.StalfosAmbush, Game.Link.X, Game.Link.Y);
            ctx.Log($"traps own: {mine} place {mine.Place} room {mine.Room} floor {mine.Floor}");
            mine.Room = (RoomId)W;
        });
        hold(Buttons.None, 30, "...");
        act("not W's", () => { Log("one of W on Link in E: nothing"); mine.Room = (RoomId)E; });
        hold(Buttons.None, 5, "...");
        act("E's", () => { Log("the same given to E: four"); foreach (var s in All((SpriteId)0xa7)) s.Kill(); });
        hold(Buttons.None, 100, "they die");
        act("nine", () =>
        {
            var made = Enumerable.Range(0, 9).Select(i => Game.World.Traps.Spawn(TrapKind.Wallmasters, Game.Link.X, Game.Link.Y)).ToList();
            ctx.Log($"traps nine: {string.Join(" ", made.Select(t => t?.Place.ToString() ?? "none"))}, {Game.World.Traps.Count()} there");
            made[0].Kind = TrapKind.FallingZols;
            made[1].Remove();
            Log("eight of one's own, one changed, one taken away");
            Game.World.Traps.Clear();
            Log("none");
        });
        hold(Buttons.None, 30, "end");
        return W;
    }

    private sealed class Asker : ModSpriteType
    {
        public Sprite Other;
        public string Answer;
        public override string Id => "asker";
        public override void Update(Sprite self) => Answer ??= Other?.LeaveGameSlot().ToString();
    }

    private static int Slots(ModContext ctx, Func<RoomDefinition> newRoom, Walk go, Action<Buttons, int, string> hold, Action<string, Action> act, Func<string> where)
    {
        const int Here = 0x1310;
        var room = newRoom();
        WayIn(room);
        Game.World.Rooms[(RoomId)Here].Set(room);
        var asker = ctx.RegisterSprite(new Asker());
        Sprite rat = null, pit = null, sand = null;
        int X(int x) => Game.World.Rooms[(RoomId)Here].WorldX(x);
        int Y(int y) => Game.World.Rooms[(RoomId)Here].WorldY(y);
        // what the game does when an enemy throws or drops something
        int GameMakes()
        {
            int k = Triforge.ZeldaGame.Sprite.Sprite_SpawnDynamically(0, 0xd8, out _);
            if (k >= 0) Ram.sprite_state[k] = 0;
            return k;
        }
        void Log(string what)
        {
            sand = All((SpriteId)0x64).FirstOrDefault() ?? sand;
            ctx.Log($"slots {what}: {where()} {string.Join(" ", Game.Actors.Sprites.OrderBy(s => s.Slot).Select(s => $"{s.Slot}:{(int)s.GameType:x}"))} | the game's own next: {GameMakes()} | pit {pit?.Slot} knows {pit?.HeadDirection}, its Debirando {sand?.Slot} state {sand?.AiState} hp {sand?.Health}");
        }
        go(Here, 0x100, 0x180, "up", 300);
        act("pit", () => pit = Game.Sprites[(SpriteId)0x63].Spawn(X(0xc0), Y(0x100)));
        hold(Buttons.None, 90, "it digs");
        act("rats", () =>
        {
            while (Enumerable.Range(0, 16).Any(k => Ram.sprite_state[k] == 0))
                rat = Game.Sprites[SpriteId.Rat].Spawn(X(0x60 + Random.Shared.Next(0x100)), Y(0x60 + Random.Shared.Next(0x80)));
        });
        hold(Buttons.None, 30, "...");
        act("full", () => Log("sixteen"));
        act("asked in a turn", () => { asker.Other = rat; asker.Spawn(X(0x40), Y(0x40)); });
        hold(Buttons.None, 5, "...");
        act("a rat leaves", () =>
        {
            ctx.Log($"slots asked from a sprite's turn: {asker.Answer} (False), the rat in {rat.Slot}");
            (int slot, int x, int y, int hp) = (rat.Slot, rat.X, rat.Y, rat.Health);
            bool left = rat.LeaveGameSlot();
            ctx.Log($"slots a rat leaves: {left} {slot} -> {rat.Slot} exists {rat.Exists} alive {rat.IsAlive} same place {rat.X == x && rat.Y == y} same health {rat.Health == hp} again {rat.LeaveGameSlot()}");
            Log("a place free");
        });
        act("the pit and its Debirando", () =>
        {
            ctx.Log($"slots the Debirando leaves {sand.LeaveGameSlot()}, its pit {pit.LeaveGameSlot()}");
            Log("both past the sixteen");
        });
        for (int i = 0; i < 4; i++)
        {
            hold(Buttons.None, 110, "they live");
            act("later", () => Log($"later (the rat at {rat.X:x},{rat.Y:x})"));
        }
        bool told = false;
        act("the rat dies", () => { rat.SpriteType.Died.Subscribe(e => told |= ReferenceEquals(e.Actor, rat)); rat.Kill(); });
        hold(Buttons.None, 90, "it dies");
        act("dead", () => { ctx.Log($"slots the rat dead: exists {rat.Exists} told with the same object {told}"); sand.Kill(); });
        hold(Buttons.None, 120, "the Debirando dies");
        act("its pit", () => Log("the Debirando dead: its pit goes too"));
        hold(Buttons.None, 30, "end");
        return Here;
    }

    private static int Behind(Func<RoomDefinition> newRoom, Walk go)
    {
        const int Here = 0x1330, Empty = 0x1ec;
        var room = newRoom();
        WayIn(room);
        Game.World.Rooms[(RoomId)Here].Set(room);
        Game.Events.World.RoomDrawn.Subscribe(e =>
        {
            if ((int)(Game.World.LoadedRoom ?? 0) == Here)
                for (int x = 10; x < 58; x += 8)
                    for (int y = 10; y < 44; y++)
                        for (int i = 0; i < 4; i++) e.Room.SetDrawnTile(x + i, y, Empty);
        });
        ModImage Stripe(uint color) => new(8, 256, Enumerable.Repeat(color, 8 * 256).ToArray());
        ModImage red = Stripe(0xffff0000), blue = Stripe(0xff0000ff);
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if ((int)(Game.World.LoadedRoom ?? 0) != Here) return;
            var r = Game.World.Rooms[(RoomId)Here];
            for (int x = 10; x < 58; x += 8)
            {
                Game.Graphics.DrawBackdropWorld(red, 0, r.WorldX(x * 8 + 4), r.WorldY(80));
                Game.Graphics.DrawBackdrop(blue, 0, r.WorldX(x * 8 + 20) - Game.Camera.X, r.WorldY(80) - Game.Camera.Y);
            }
        });
        go(Here, 0x100, 0x180, "up", 300);
        go(Here, 0x60, 0x180, "left", 300);
        go(Here, 0x1a0, 0x180, "right", 400);
        go(Here, 0x60, 0x180, "left again", 400);
        return Here;
    }

    private static int Stands(ModContext ctx, Func<RoomDefinition> newRoom, Walk go, Action<Buttons, int, string> hold, Action<string, Action> act, Func<string> where)
    {
        const int Mine = 0x1320;
        // the first of the game's rooms with a chest and a small key's door among its first four
        int gameRoom = -1, door = -1;
        for (int r = 0; r < 0x128 && gameRoom < 0; r++)
        {
            var d = Game.World.Rooms[(RoomId)r].Definition;
            var doors = d.Doors.SelectMany(l => l).Take(4).ToList();
            int i = doors.FindIndex(x => x.DoorType == RoomDoorType.SmallKey);
            if (i >= 0 && d.Chests.Count > 0 && d.StairDestination(0) != 0) (gameRoom, door) = (r, i);
        }
        var game = Game.World.Rooms[(RoomId)gameRoom];
        var mine = Game.World.Rooms[(RoomId)Mine];
        ctx.Log($"stands the game's room {gameRoom:x} {game.Name}: {game.Chests.Count} chests, its key door is number {door}: {string.Join(" ", game.Definition.Doors.SelectMany(l => l).Select(x => $"{x.Side}{x.Position}:{x.DoorType}"))}");
        // the mod's: a floor of its own, with a chest and doors in the same order
        var def = newRoom();
        RoomDoor[] others = { new(Facing.Left, 1, 0), new(Facing.Right, 7, 0), new(Facing.Up, 2, 0), new(Facing.Up, 0, 0) };
        for (int i = 0; i < 4; i++)
            def.Doors[2].Add(i == door ? new RoomDoor(Facing.Up, 1, RoomDoorType.SmallKey) : others[i]);
        WayIn(def);
        def.Objects[0].Add(RoomObject.Chest(40, 30));
        foreach (var c in game.Chests) def.Chests.Add(c);
        mine.Set(def);
        mine.StandsFor = game.Id;
        Game.Events.Player.ItemGiving.Subscribe(e => ctx.Log($"stands item {e.Item} from {e.Source.Kind} {e.Source.ChestIndex} of {e.Source.Room?.Name}"));
        Game.Events.World.RoomEntered.Subscribe(e => ctx.Log($"stands entered {e.Room.Name}"));
        Game.Events.World.RoomChanged.Subscribe(e => ctx.Log($"stands changed {e.Room.Name}"));
        bool shut = false;
        Game.Events.Frame.Ended.Subscribe(_ => { if (!shut && Game.World.IsIndoors) { shut = true; game.Flags = 0; } });   // (the test's game file has been there)
        void Log(string what) =>
            ctx.Log($"stands {what}: {where()} Room {Game.World.Room} LoadedRoom {(int)(Game.World.LoadedRoom ?? 0):x} game's here {game.IsHere} mine here {mine.IsHere} flags game {game.Flags:x4} mine {mine.Flags:x4} " +
                    $"chest {game.IsChestOpened(0)}/{mine.IsChestOpened(0)} keys {Game.Memory.link_num_keys} doors open now {Ram.dung_door_opened:x4} chest's tile {Ram.Get_dung_bg2_attr_table(30 * 64 + 40):x}");
        act("in", () => { Game.Memory.link_num_keys = 1; Log("in the mod's room"); });
        go(Mine, 0x148, 0x180, "up", 300);
        go(Mine, 0x148, 0x110, "below the chest", 300);
        hold(Buttons.Up, 20, "against it");
        hold(Buttons.A, 6, "open it");
        hold(Buttons.None, 200, "take it");
        act("chest", () => Log("the chest opened"));
        go(Mine, 0x180, 0x118, "beside it", 300);
        go(Mine, 0x180, 0x60, "up", 400);
        go(Mine, 0x100, 0x60, "below the key door", 300);
        hold(Buttons.Up, 34, "push it");
        act("door", () => Log("the door unlocked"));
        hold(Buttons.Down, 30, "back");
        act("the game's", () => Game.World.Rooms.Enter(game.Id, 32, 40));
        hold(Buttons.None, 60, "...");
        act("in the game's", () =>
        {
            Log("in the game's own room");
            game.SetChestOpened(0, false);
            Log("its chest closed again");
        });
        act("back", () => Game.World.Rooms.Enter((RoomId)Mine, 32, 40));
        hold(Buttons.None, 60, "...");
        act("in mine again", () => { Log("in the mod's again: the chest closed, the door open"); mine.StandsFor = null; Log("a room of its own"); });
        hold(Buttons.None, 30, "end");
        return Mine;
    }
}
